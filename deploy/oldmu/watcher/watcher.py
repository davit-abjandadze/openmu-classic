r"""Old MU local receiver. Run from E:\OldMU\PvPWatcher\app with Python 3.13."""
import base64
import datetime as dt
import http.server
import json
import math
import os
from pathlib import Path
import subprocess
import sys
import threading
import time
import uuid

ROOT = Path(r"E:\OldMU\PvPWatcher")
PG = Path(r"C:\Program Files\PostgreSQL\18\bin")
APP = Path(__file__).resolve().parent
PORT = 17862
STATUS = "waiting"
EMPTY = str(uuid.UUID(int=0))
# Per item and class: base damage, staff rise or defense compared to the best item of the Kundun boxes the class can wear;
# for wings their generation. Exported from the game configuration of the server.
ITEMS = json.loads((APP / "items.json").read_text(encoding="utf-8"))
AMMUNITION = {(4, 7), (4, 15)}
LEVEL_BONUS = (0, 3, 6, 9, 12, 15, 18, 21, 24, 27, 31, 36, 42, 49, 57, 66)
# Stat points per class line: at level 1, per level and per reset.
POINTS = {0: (62, 5, 500), 4: (83, 5, 500), 8: (82, 5, 500), 12: (104, 7, 600)}
# Damage dealt / damage taken with a Guardian Angel or an Imp.
PETS = {0: 1/0.8, 1: 1.3}
# What an advantage is worth in logits: 33 series of 200 duels between equal classes in the V15.1 simulator (2026-12-23), where only one
# side was changed. The pairs are the values at up to 7 and at 55 resets. Real players differ in skill, too, so their results are less
# certain than these chances.
WORTH = dict(progress=15, damage=5, start=5, weapon=(0.018, 0), armor=(0.03, 0), weapon_options=(0.38, 0.26), options=(0.09, 0.06))
# The largest chance of a fight which counts as equal.
FAIR = 0.6
# An advantage which would give a larger chance on its own is a big one.
BIG = 0.75
CLASSES = {0: "SM", 4: "BK", 8: "ELF", 12: "MG", 16: "DL", 20: "SUM", 24: "RF"}
# Only cursor bytes traverse stdin to the socket. Nothing is stored on the game host.
RELAY = """
import glob, os, socket, struct, sys, uuid
paths = sorted(glob.glob('openmu/deploy/oldmu/control/pvp-*.sock'), key=os.path.getmtime, reverse=True)
for path in paths[:4]:
    with socket.socket(socket.AF_UNIX) as sock:
        sock.settimeout(6)
        try:
            sock.connect(path)
        except OSError:
            continue
        sock.sendall(uuid.UUID(sys.argv[1]).bytes_le + struct.pack('<q', int(sys.argv[2])))
        with sock.makefile('rb') as stream:
            sys.stdout.buffer.write(stream.read(33554432 + 4096))
        break
else:
    sys.exit(44)
"""
SCHEMA = """
CREATE TABLE IF NOT EXISTS fight (
 id uuid PRIMARY KEY, session uuid NOT NULL, seq bigint NOT NULL,
 ended timestamptz NOT NULL, body jsonb NOT NULL, UNIQUE(session,seq)
);
CREATE INDEX IF NOT EXISTS by_end ON fight(ended DESC);
CREATE TABLE IF NOT EXISTS daily (
 day date, version text, mode text, line_a int, line_b int, result text, n bigint,
 PRIMARY KEY(day,version,mode,line_a,line_b,result)
);
CREATE TABLE IF NOT EXISTS stream (
 session uuid PRIMARY KEY, pos bigint NOT NULL, lost bigint NOT NULL,
 gaps bigint NOT NULL, seen timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE IF NOT EXISTS interruption (
 at timestamptz DEFAULT now(), reason text NOT NULL
);
ALTER TABLE stream ADD COLUMN IF NOT EXISTS errors bigint NOT NULL DEFAULT 0;
"""
LIMIT = 3000
# Older records retain only daily counts per version, matchup, outcome and mode.
ARCHIVE = """
BEGIN;
WITH retired AS (
  DELETE FROM fight WHERE ended < now()-interval '30 days' RETURNING ended, body
)
INSERT INTO daily (day,version,mode,line_a,line_b,result,n)
SELECT ended::date, body->>'version',body->>'mode', (body#>>'{sides,0,profile,line}')::int,
       (body#>>'{sides,1,profile,line}')::int,coalesce(body->>'winner',body->>'reason'),count(*)
FROM retired GROUP BY 1,2,3,4,5,6
ON CONFLICT (day,version,mode,line_a,line_b,result) DO UPDATE SET n=daily.n+excluded.n;
DELETE FROM daily WHERE day < current_date-180;
DELETE FROM interruption WHERE at < now()-interval '180 days';
COMMIT;
"""
CURSOR = "SELECT session, pos FROM stream ORDER BY seen DESC LIMIT 1"


def sql(query):
    if ROOT.resolve(strict=True) != ROOT or (ROOT / "postgres").resolve(strict=True) != ROOT / "postgres":
        raise RuntimeError("Unexpected storage path")
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith("PG")}
    env.update(PGPASSWORD=(ROOT / "local.pw").read_text().strip(), PGCLIENTENCODING="UTF8",
               PGCONNECT_TIMEOUT="10", PGTZ="UTC")
    check = """DO $$ BEGIN
      IF lower(replace(current_setting('data_directory'),chr(92),'/')) <> 'e:/oldmu/pvpwatcher/postgres'
      THEN RAISE EXCEPTION 'Incorrect data directory'; END IF; END $$;
    """
    proc = subprocess.run([PG / "psql.exe", "-X", "-qAtw", "-v", "ON_ERROR_STOP=1",
                           "-h", "127.0.0.1", "-p", "55438", "-U", "watcher", "-d", "postgres"],
                          input=(check + query).encode(), capture_output=True, env=env,
                          timeout=25, creationflags=subprocess.CREATE_NO_WINDOW)
    if proc.returncode:
        raise RuntimeError("Database operation failed")
    return proc.stdout.decode().strip()


def cursor():
    row = sql(CURSOR)
    if not row:
        return EMPTY, 0
    session, seq = row.split("|")
    return str(uuid.UUID(session)), int(seq)


def pull(session, pos):
    key = Path.home() / ".ssh" / "claudent_ed25519"
    server = os.environ.get("WATCHER_HOST", "admini@192.168.0.114")
    proc = subprocess.run(["ssh.exe", "-T", "-o", "BatchMode=yes", "-o", "StrictHostKeyChecking=yes",
                           "-o", "ConnectTimeout=6", "-o", "IdentitiesOnly=yes", "-i", key,
                           "--", server, "python3", "-B", "-", str(uuid.UUID(session)), str(int(pos))],
                          input=RELAY.encode(), capture_output=True, timeout=18,
                          creationflags=subprocess.CREATE_NO_WINDOW)
    if proc.returncode == 44:
        return None
    if proc.returncode:
        raise ConnectionError()
    return json.loads(proc.stdout)


def transaction(batch, previous, pos, outage):
    session = str(uuid.UUID(batch["session"]))
    changed = previous != session
    if changed:
        pos = 0
    gaps = 0
    for row in batch["items"]:
        seq = int(row["seq"])
        if seq <= pos or seq > int(batch["latest"]):
            raise ValueError("Sequence")
        gaps += seq - pos - 1
        pos = seq
        fight = row["fight"]
        uuid.UUID(fight["id"])
        summarize(dict(fight, sides=[s.copy() for s in fight["sides"]]))
    payload = base64.b64encode(json.dumps(batch["items"], allow_nan=False).encode()).decode()
    note = "restart" if changed and previous != EMPTY else "offline" if outage else None
    marker = f"INSERT INTO interruption(reason) VALUES ('{note}');" if note else ""
    query = f"""
    BEGIN;
    INSERT INTO fight SELECT (r->'fight'->>'id')::uuid, '{session}', (r->>'seq')::bigint,
        (r->'fight'->>'end')::timestamptz, r->'fight'
        FROM jsonb_array_elements(convert_from(decode('{payload}','base64'),'UTF8')::jsonb) r
        ON CONFLICT (id) DO NOTHING;
    INSERT INTO stream (session,pos,lost,gaps,seen,errors)
        VALUES ('{session}',{pos},{int(batch['lost'])},{gaps},now(),{int(batch.get('errors', 0))})
        ON CONFLICT (session) DO UPDATE SET pos=greatest(stream.pos,excluded.pos),
          lost=excluded.lost, errors=excluded.errors, gaps=stream.gaps+CASE WHEN stream.pos<excluded.pos
          THEN excluded.gaps ELSE 0 END, seen=now();
    {marker}
    COMMIT;
    """
    return query, session, pos


def collect():
    global STATUS
    outage = False
    session, pos = EMPTY, 0
    initialized = False
    last_cleanup = 0
    while True:
        delay = 10
        try:
            if not initialized:
                # Here and not at the start of the program: a disk which is busy after the logon must not end it.
                sql(SCHEMA)
                session, pos = cursor()
                outage = session != EMPTY and sql("SELECT max(seen)<now()-interval '45 seconds' FROM stream") == "t"
                initialized = True
            if time.monotonic() >= last_cleanup:
                sql(ARCHIVE)
                last_cleanup = time.monotonic() + 3600
            if not (ROOT / "postgres").is_dir():
                raise OSError()
            batch = pull(session, pos)
            if batch is None:
                STATUS = "disabled"
            else:
                query, new_session, new_pos = transaction(batch, session, pos, outage)
                sql(query)
                session, pos = new_session, new_pos
                STATUS = "online"
                if len(batch["items"]) == 100:
                    delay = 0.5
        except (ConnectionError, subprocess.TimeoutExpired):
            STATUS = "offline"
        except (OSError, RuntimeError):
            initialized = False
            STATUS = "storage"
        except (ValueError, KeyError, TypeError, IndexError, AttributeError):
            STATUS = "invalid"
        outage = STATUS != "online" and session != EMPTY
        time.sleep(delay)


def ratio(share):
    """The logarithm of a share, so that advantages can be added up. Limited, because nothing is worth more than everything."""
    return math.log(min(max(share, 0.05), 1))


def progress(p):
    """Stage of the character, and the share of its stat points which are spent."""
    stage = max(p["level"] + 100*p["reset"], 1)
    base, per_level, per_reset = POINTS.get(p["line"], POINTS[4])
    return stage, min(sum(p["build"]) / (base + per_level*(p["level"]-1) + per_reset*p["reset"]), 1)


def rating(p, item):
    """The item compared to the best one of the class; None if it's not in the table."""
    return ITEMS.get(f"{item['group']}-{item['number']}", {}).get(str(p["line"]))


def is_weapon(item):
    return item["slot"] < 2 and item["group"] in range(6) and (item["group"], item["number"]) not in AMMUNITION


def is_known(p):
    """Whether the strength of everything the fighter wears can be told."""
    gear = p["gear"]
    return bool(gear) and all(i["number"] is not None for i in gear) \
        and all(rating(p, i) is not None for i in gear if is_weapon(i) or 2 <= i["slot"] <= 6) \
        and all(f"12-{i['number']}" in ITEMS for i in gear if i["slot"] == 7)


def wings(item):
    """Damage dealt / damage taken with these wings at their level."""
    generation = ITEMS.get(f"12-{item['number']}") if item else None
    if generation is None:
        return 1
    deal, take = ((1.12, 0.88), (1.32, 0.75))[generation-1]
    return (deal + (0.02, 0.01)[generation-1]*item["level"]) / (take - 0.02*item["level"])


def equipment(p):
    """
    Weapon and armor in points of damage and defense below the best ones of the class, and the number of excellent options.
    An armor piece counts by the average, because the MG has no helmet, and so does a weapon of two.
    """
    slots = {i["slot"]: i for i in p["gear"]}

    def piece(item):
        return (rating(p, item) or 0) + LEVEL_BONUS[min(item["level"], 15)]

    def options(items):
        return sum(len(i["excellent"]) for i in items if i) / max(len(items), 1)

    weapons = [i for i in p["gear"] if is_weapon(i)]
    armor = [slots.get(s) for s in range(2, 7) if s != 2 or p["line"] != 12]
    return dict(weapon=max(map(piece, weapons), default=-100),
                armor=sum(piece(i) if i else -45 for i in armor)/len(armor),
                weapon_options=options(weapons), options=5*options(armor) + 3*options([slots.get(s) for s in (9, 10, 11)]))


def endurance(p):
    """Share of its full life with which a fighter starts. The shield takes 90 % of the damage while it lasts."""
    def life(hp, sd):
        return hp/0.1 if hp/0.1 <= sd/0.9 else hp + sd
    return life(p["hp"], p["sd"]) / life(p["maxHp"], p["maxSd"]) if p["maxHp"] > 0 else 0


def edges(a, b):
    """What the first fighter is ahead of the second one before the fight, per cause, in logits. The class doesn't count."""
    (stage_a, spent_a), (stage_b, spent_b) = progress(a), progress(b)
    x, y = equipment(a), equipment(b)
    # Points of weapon and armor matter less, the more stats the fighters have.
    late = min(max(math.log(math.sqrt(stage_a*stage_b)/1100) / math.log(5900/1100), 0), 1)
    slot = [{i["slot"]: i for i in p["gear"]} for p in (a, b)]
    pet = [PETS.get(s[8]["number"], 1) if 8 in s else 1 for s in slot]
    result = dict(
        progress=WORTH["progress"] * math.log(stage_a/stage_b),
        points=WORTH["progress"] * (ratio(spent_a)-ratio(spent_b)),
        wings=WORTH["damage"] * math.log(wings(slot[0].get(7))/wings(slot[1].get(7))),
        pet=WORTH["damage"] * math.log(pet[0]/pet[1]),
        start=WORTH["start"] * (ratio(endurance(a))-ratio(endurance(b))))
    for key in ("weapon", "weapon_options", "armor", "options"):
        early, end = WORTH[key]
        result[key] = (early + (end-early)*late) * (x[key]-y[key])
    return {k: round(v, 3) for k, v in result.items()}


def external_buffs(p):
    """Effects given by other players. Records before the source was kept compare every effect."""
    return {x["id"] if isinstance(x, dict) else x for x in p["buffs"]
            if not isinstance(x, dict) or x.get("external")}


def classify(f, chance):
    a, b = [x["profile"] for x in f["sides"]]
    reasons = []
    if f["group"] or f["assisted"]:
        reasons.append("group")
    if a["bot"] or b["bot"]:
        reasons.append("bot")
    if f.get("mixed"):
        reasons.append("version")
    if f.get("partial"):
        reasons.append("partial")
    if f["reason"] not in ("kill", "score") or f["winner"] not in (0, 1):
        reasons.append("incomplete")
    if min(endurance(a), endurance(b)) < 0.5:
        reasons.append("start")
    # Both sides agreed to an official match, so a one-sided win there is a real result.
    if f["mode"] == "open" and any(
            not any(int(k) >= 0 and v["hits"]+v["misses"] > 0 for k, v in side["skills"].items())
            for side in f["sides"]):
        reasons.append("oneway")
    if not (is_known(a) and is_known(b)):
        reasons.append("unknown")
    if abs(sum(i["ancient"] for i in a["gear"]) - sum(i["ancient"] for i in b["gear"])) > 1:
        # The bonus of an ancient set isn't measured.
        reasons.append("ancient")
    if external_buffs(a) != external_buffs(b):
        reasons.append("buffs")
    if max(chance, 1-chance) > FAIR:
        reasons.append("unequal")
    if max(chance, 1-chance) <= BIG and max(map(abs, f["edges"].values())) > math.log(BIG/(1-BIG)):
        # Big advantages on both sides cancel each other out, where the chance was up to 14 points off in the simulator.
        reasons.append("offset")
    return reasons


def stamp(value):
    return dt.datetime.fromisoformat(value)


def summarize(f):
    for side in f["sides"]:
        p = side["profile"]
        values = p["build"]
        side["class"] = CLASSES.get(p["line"], str(p["line"]))
        side["style"] = ("STR", "AGI", "VIT", "ENE", "CMD")[values.index(max(values))]
        side["damage"] = sum(x["hp"]+x["sd"] for k, x in side["skills"].items() if k != "-1")
        side["reflect"] = sum(x["hp"]+x["sd"] for k, x in side["skills"].items() if k == "-1")
    f["seconds"] = max(0, (stamp(f["end"]) - stamp(f["start"])).total_seconds())
    f["edges"] = edges(*(s["profile"] for s in f["sides"]))
    # Win chance of the first side if both classes were equally strong.
    f["chance"] = round(1 / (1+math.exp(-sum(f["edges"].values()))), 3)
    f["flags"] = classify(f, f["chance"])
    return f


def dashboard():
    rows = sql(f"""SELECT json_build_object('total',(SELECT count(*) FROM fight),
      'seen',max(seen),'lost',coalesce(sum(lost),0),'errors',coalesce(sum(errors),0),
      'gaps',coalesce(sum(gaps),0),'breaks',(SELECT count(*) FROM interruption)) FROM stream;
      SELECT body FROM fight ORDER BY ended DESC LIMIT {LIMIT};""").splitlines()
    return dict(json.loads(rows[0]), status=STATUS, limit=LIMIT,
                fights=[summarize(json.loads(x)) for x in rows[1:]])


class Panel(http.server.BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        if self.headers.get("Host") != f"127.0.0.1:{PORT}" or self.path not in ("/", "/data"):
            self.send_error(404)
            return
        try:
            if self.path == "/":
                content, kind = (APP/"panel.html").read_bytes(), "text/html"
            else:
                content, kind = json.dumps(dashboard(), ensure_ascii=False).encode(), "application/json"
        except Exception:
            self.send_error(503)
            return
        self.send_response(200)
        self.send_header("Content-Type", kind+"; charset=utf-8")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Security-Policy", "default-src 'none'; connect-src 'self'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; frame-ancestors 'none'")
        self.send_header("Content-Length", str(len(content)))
        self.end_headers()
        self.wfile.write(content)


if __name__ == "__main__":
    if APP != ROOT / "app":
        sys.exit("Install in E:/OldMU/PvPWatcher/app")
    # Windows would let a second receiver share the port otherwise.
    http.server.ThreadingHTTPServer.allow_reuse_address = False
    # Browsers keep spare connections open, which would block a server with a single thread.
    with http.server.ThreadingHTTPServer(("127.0.0.1", PORT), Panel) as httpd:
        if "--local" in sys.argv:
            sql(SCHEMA)
        else:
            threading.Thread(target=collect, daemon=True).start()
        httpd.serve_forever()
