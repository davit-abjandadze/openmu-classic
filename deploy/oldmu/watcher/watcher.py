r"""Old MU local receiver. Run from E:\OldMU\PvPWatcher\app with Python 3.13."""
import base64
import datetime as dt
import http.server
import json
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
               PGCONNECT_TIMEOUT="3", PGTZ="UTC")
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


def gear_scores(p):
    """Provisional score per equipment slot, not an estimate of class-specific power."""
    return {i["slot"]: 1+i["level"]+len(i["excellent"])+2*int(i["ancient"]) for i in p["gear"]}


def external_buffs(p):
    """Effects given by other players. Records before the source was kept compare every effect."""
    return {x["id"] if isinstance(x, dict) else x for x in p["buffs"]
            if not isinstance(x, dict) or x.get("external")}


def classify(f):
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
    if abs(a["reset"] - b["reset"]) > 1 or abs(a["level"] - b["level"]) > 40:
        reasons.append("progress")
    if any(p["maxHp"] <= 0 or p["hp"] < 0.9*p["maxHp"] or
           (p["maxSd"] > 0 and p["sd"] < 0.9*p["maxSd"]) for p in (a, b)):
        reasons.append("start")
    # Both sides agreed to an official match, so a one-sided win there is a real result.
    if f["mode"] == "open" and any(
            not any(int(k) >= 0 and v["hits"]+v["misses"] > 0 for k, v in side["skills"].items())
            for side in f["sides"]):
        reasons.append("oneway")
    if any(not p["gear"] or any(i["number"] is None for i in p["gear"]) for p in (a, b)):
        reasons.append("unknown")
    else:
        # Classes have different slots (no helmet for MG, no shield with two-handed weapons),
        # so only the slots both sides use are compared, by their average.
        x, y = gear_scores(a), gear_scores(b)
        common = x.keys() & y.keys()
        if not common:
            reasons.append("unknown")
        else:
            mx, my = (sum(g[s] for s in common) / len(common) for g in (x, y))
            if min(mx, my) < 0.8 * max(mx, my):
                reasons.append("gear")
    if external_buffs(a) != external_buffs(b):
        reasons.append("buffs")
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
    f["flags"] = classify(f)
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
    with http.server.HTTPServer(("127.0.0.1", PORT), Panel) as httpd:
        sql(SCHEMA)
        if "--local" not in sys.argv:
            threading.Thread(target=collect, daemon=True).start()
        httpd.serve_forever()
