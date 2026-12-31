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
import urllib.parse
import uuid

ROOT = Path(r"E:\OldMU\PvPWatcher")
PG = Path(r"C:\Program Files\PostgreSQL\18\bin")
APP = Path(__file__).resolve().parent
PORT = 17862
STATUS = "waiting"
HUNT_STATUS = "waiting"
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
# A class which hits monsters with less than these shares of the average class is weak or very weak; the reverse is strong.
WEAK, VERY_WEAK = 0.8, 0.6
# Fewer characters or less fighting time say little about a class.
ENOUGH_PLAYERS, ENOUGH_SECONDS = 3, 3600
# An energy elf helps others, so it's no measure for the damage of a class.
HELPER = "ELF ENE"
# The first reset count of each group in which hunters are compared.
TIERS = (0, 3, 6, 11, 21)
# How the damage grows with level + 100 * resets, measured with one class at 1 to 20 resets (2026-12-30). It only evens out the
# differences within a group of resets.
GROWTH = 1.15
WHO = {"": "true", "solo": "NOT party", "party": "party", "online": "NOT offline", "offline": "offline", "event": "event"}
CLASSES = {0: "SM", 4: "BK", 8: "ELF", 12: "MG", 16: "DL", 20: "SUM", 24: "RF"}
# Only cursor bytes traverse stdin to the socket. Nothing is stored on the game host.
RELAY = """
import glob, os, socket, struct, sys, uuid
paths = sorted(glob.glob('openmu/deploy/oldmu/control/' + sys.argv[3] + '-*.sock'), key=os.path.getmtime, reverse=True)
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
CREATE TABLE IF NOT EXISTS hunt (
 id uuid PRIMARY KEY, session uuid NOT NULL, seq bigint NOT NULL, ended timestamptz NOT NULL,
 player text NOT NULL, name text NOT NULL, kind text NOT NULL, reset int NOT NULL, level int NOT NULL,
 weapon real NOT NULL, map int, party boolean NOT NULL, event boolean NOT NULL, offline boolean NOT NULL,
 buffed boolean NOT NULL, seconds real NOT NULL, skills jsonb NOT NULL, UNIQUE(session,seq)
);
CREATE INDEX IF NOT EXISTS hunt_end ON hunt(ended);
CREATE TABLE IF NOT EXISTS prey (
 hunt uuid REFERENCES hunt ON DELETE CASCADE, monster int, name text NOT NULL, level int NOT NULL,
 hits int NOT NULL, misses int NOT NULL, damage float8 NOT NULL, dealt float8 NOT NULL, kills int NOT NULL,
 PRIMARY KEY(hunt,monster)
);
CREATE TABLE IF NOT EXISTS hunt_stream (
 session uuid PRIMARY KEY, pos bigint NOT NULL, lost bigint NOT NULL, errors bigint NOT NULL, seen timestamptz NOT NULL
);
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
DELETE FROM hunt WHERE ended < now()-interval '30 days';
COMMIT;
"""
CURSOR = "SELECT session, pos FROM stream ORDER BY seen DESC LIMIT 1"
HUNT_CURSOR = CURSOR.replace("stream", "hunt_stream")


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


def cursor(query=CURSOR):
    row = sql(query)
    if not row:
        return EMPTY, 0
    session, seq = row.split("|")
    return str(uuid.UUID(session)), int(seq)


def pull(session, pos, channel="pvp"):
    key = Path.home() / ".ssh" / "claudent_ed25519"
    server = os.environ.get("WATCHER_HOST", "admini@192.168.0.114")
    proc = subprocess.run(["ssh.exe", "-T", "-o", "BatchMode=yes", "-o", "StrictHostKeyChecking=yes",
                           "-o", "ConnectTimeout=6", "-o", "IdentitiesOnly=yes", "-i", key,
                           "--", server, "python3", "-B", "-", str(uuid.UUID(session)), str(int(pos)), channel],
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


def kind(p):
    """The class of a hunter. A MG and an elf are two very different ones, depending on their stats."""
    strength, agility, _, energy, _ = p["build"]
    name = CLASSES.get(p["line"], str(p["line"]))
    if p["line"] == 12:
        name += " ENE" if energy > strength else " STR"
    if p["line"] == 8:
        name += " ENE" if energy > agility else " AGI"
    return name


def hunt_transaction(batch, previous, pos):
    session = str(uuid.UUID(batch["session"]))
    if previous != session:
        pos = 0
    hunts, prey = [], []
    for row in batch["items"]:
        seq = int(row["seq"])
        if seq <= pos or seq > int(batch["latest"]):
            raise ValueError("Sequence")
        pos = seq
        h = row["fight"]
        p = h["profile"]
        if p["bot"]:
            continue
        hunts.append(dict(id=str(uuid.UUID(h["id"])), session=session, seq=seq, ended=h["end"], player=p["id"], name=h["name"],
                          kind=kind(p), reset=int(p["reset"]), level=int(p["level"]), weapon=equipment(p)["weapon"], map=h["map"],
                          party=h["party"], event=h["event"], offline=h["offline"], buffed=h["damageBuff"],
                          seconds=h["seconds"], skills=h["skills"]))
        prey += [dict(hunt=h["id"], monster=int(number), name=m["name"], level=int(m["level"]), hits=m["hits"], misses=m["misses"],
                      damage=m["damage"], dealt=m["dealt"], kills=m["kills"]) for number, m in h["monsters"].items()]

    def rows(table, values):
        payload = base64.b64encode(json.dumps(values, allow_nan=False).encode()).decode()
        return (f"INSERT INTO {table} SELECT * FROM jsonb_populate_recordset(null::{table}, "
                f"convert_from(decode('{payload}','base64'),'UTF8')::jsonb) ON CONFLICT DO NOTHING;")
    query = f"""
    BEGIN;
    {rows("hunt", hunts)}
    {rows("prey", prey)}
    INSERT INTO hunt_stream (session,pos,lost,errors,seen)
        VALUES ('{session}',{pos},{int(batch['lost'])},{int(batch.get('errors', 0))},now())
        ON CONFLICT (session) DO UPDATE SET pos=greatest(hunt_stream.pos,excluded.pos),
          lost=excluded.lost, errors=excluded.errors, seen=now();
    COMMIT;
    """
    return query, session, pos


def collect_hunts():
    """Reads the hunts apart from the fights, so that neither holds up the other. The tables are created by collect()."""
    global HUNT_STATUS
    session, pos, initialized = EMPTY, 0, False
    while True:
        delay = 60
        try:
            if not initialized:
                session, pos = cursor(HUNT_CURSOR)
                initialized = True
            batch = pull(session, pos, "pve")
            if batch is None:
                HUNT_STATUS = "disabled"
            else:
                query, new_session, new_pos = hunt_transaction(batch, session, pos)
                sql(query)
                session, pos = new_session, new_pos
                HUNT_STATUS = "online"
                if len(batch["items"]) == 100:
                    delay = 0.5
        except (ConnectionError, subprocess.TimeoutExpired):
            HUNT_STATUS = "offline"
        except (OSError, RuntimeError):
            initialized = False
            HUNT_STATUS = "storage"
            delay = 10
        except (ValueError, KeyError, TypeError, IndexError, AttributeError):
            HUNT_STATUS = "invalid"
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


def load_hunts(days, who):
    """
    One row per hunter, resets and monster. The time of a hunt is split by the attacks on each monster, because the attacks of an
    area skill on several kinds of monsters happen at the same time.
    """
    return json.loads(sql(f"""
      CREATE TEMP TABLE h AS SELECT * FROM hunt WHERE ended > now()-interval '{int(days)} days' AND {WHO[who]};
      SELECT json_build_object(
       'seen',(SELECT max(seen) FROM hunt_stream),'lost',(SELECT coalesce(sum(lost),0) FROM hunt_stream),
       'errors',(SELECT coalesce(sum(errors),0) FROM hunt_stream),'hunts',(SELECT count(*) FROM h),
       'rows',(SELECT coalesce(json_agg(r),'[]') FROM (
         SELECT h.player, h.kind, h.reset, p.monster, max(p.name) monster_name, max(p.level) monster_level,
           sum(h.seconds*(p.hits+p.misses)/t.attacks) seconds, sum(p.hits) hits, sum(p.misses) misses,
           sum(p.damage) damage, sum(p.dealt) dealt, sum(p.kills) kills, avg(h.level+100*h.reset) stage
         FROM h JOIN prey p ON p.hunt=h.id
         JOIN (SELECT hunt, sum(hits+misses)::float8 attacks FROM prey JOIN h ON h.id=hunt GROUP BY 1) t ON t.hunt=h.id
         WHERE t.attacks>0 GROUP BY 1,2,3,4) r),
       'people',(SELECT coalesce(json_agg(r),'[]') FROM (
         SELECT player, kind, (array_agg(name ORDER BY ended DESC))[1] AS name, (array_agg(reset ORDER BY ended DESC))[1] AS reset,
           (array_agg(level ORDER BY ended DESC))[1] AS level, (array_agg(weapon ORDER BY ended DESC))[1] AS weapon,
           sum(seconds) seconds, coalesce(sum(seconds) FILTER (WHERE buffed),0) buffed, coalesce(sum(seconds) FILTER (WHERE party),0) party
         FROM h GROUP BY 1,2) r),
       'skills',(SELECT coalesce(json_agg(r),'[]') FROM (
         SELECT h.kind, s.key::int skill, max(s.value->>'name') AS name, count(DISTINCT h.player) players, sum((s.value->>'hits')::float8) hits,
           sum((s.value->>'misses')::float8) misses, sum((s.value->>'critical')::float8) critical,
           sum((s.value->>'excellent')::float8) excellent, sum((s.value->>'damage')::float8) damage, sum((s.value->>'dealt')::float8) dealt
         FROM h, jsonb_each(h.skills) s GROUP BY 1,2) r));"""))


def tier(resets):
    return max(i for i, first in enumerate(TIERS) if resets >= first)


def average(pairs):
    """The mean of (value, weight) pairs."""
    total = sum(w for _, w in pairs)
    return sum(v*w for v, w in pairs) / total


def median(pairs):
    """The weighted median of (value, weight) pairs, so that a single odd hunter doesn't change what is usual."""
    pairs = sorted(pairs)
    half, passed = sum(w for _, w in pairs) / 2, 0
    for i, (v, w) in enumerate(pairs):
        passed += w
        if math.isclose(passed, half) and i+1 < len(pairs):
            return (v + pairs[i+1][0]) / 2
        if passed > half:
            break
    return v


def fit(cells):
    """
    How strong each class is and how easy each cell, so that value = class + cell. So classes are compared on the same monsters
    with about the same resets, although not all of them hunt everywhere. In logarithms, 0 is the average class.
    """
    values = {(k, c): (median([(v, w) for _, v, w in e]), min(sum(w for *_, w in e), ENOUGH_SECONDS))
              for c, kinds in cells.items() if len(kinds) > 1 for k, e in kinds.items()}
    groups = []
    for c in {c for _, c in values}:
        # Classes which are linked by common monsters; others can't be compared.
        linked = {k for k, x in values if x == c}
        for g in [g for g in groups if g & linked]:
            groups.remove(g)
            linked |= g
        groups.append(linked)
    if not groups:
        return {}, {}
    main = max(groups, key=len)
    by_kind, by_cell = {}, {}
    for (k, c), (v, w) in values.items():
        if k in main:
            by_kind.setdefault(k, []).append((c, v, w))
            by_cell.setdefault(c, []).append((k, v, w))
    strength, ease = dict.fromkeys(main, 0.0), {}
    measure = [k for k in main if k != HELPER] or list(main)
    for _ in range(200):
        ease = {c: average([(v-strength[k], w) for k, v, w in x]) for c, x in by_cell.items()}
        strength = {k: average([(v-ease[c], w) for c, v, w in x]) for k, x in by_kind.items()}
        middle = sum(strength[k] for k in measure) / len(measure)
        strength = {k: v-middle for k, v in strength.items()}
    return strength, ease


def compare(rows, measure, among=None):
    """The cells (monster and group of resets) with the values of the hunters in them, and what follows for the classes."""
    cells = {}
    for r in rows:
        if r["seconds"] < 60 or r["hits"] < 30 or among not in (None, tier(r["reset"])):
            continue
        value = r["dealt"]/r["seconds"] if measure == "dps" else r["damage"]/r["hits"]
        if value > 0:
            cells.setdefault((r["monster"], tier(r["reset"])), {}).setdefault(r["kind"], []).append(
                (r["player"], math.log(value) - GROWTH*math.log(max(r["stage"], 1)), min(r["seconds"], 1800)))
    return cells, *fit(cells)


def verdict(share, players, seconds):
    if share is None:
        return "none"
    if players < ENOUGH_PLAYERS or seconds < ENOUGH_SECONDS:
        return "small"
    return "very_weak" if share < VERY_WEAK else "weak" if share < WEAK else \
        "very_strong" if share > 1/VERY_WEAK else "strong" if share > 1/WEAK else "ok"


def hunting(data):
    """Compares the damage of the classes, and of each hunter with others of the same class."""
    rows, people = data["rows"], data["people"]
    cells, strength, _ = compare(rows, "dps")
    hit = compare(rows, "hit")[1]
    tiers = [compare(rows, "dps", i) for i in range(len(TIERS))]
    share = lambda table, k: round(math.exp(table[k]), 3) if k in table else None
    classes = []
    for k in sorted({p["kind"] for p in people}):
        own, group = [r for r in rows if r["kind"] == k], [p for p in people if p["kind"] == k]
        common = [e for kinds in cells.values() if len(kinds) > 1 for e in kinds.get(k, [])]
        total = {x: sum(r[x] for r in own) for x in ("seconds", "hits", "misses", "damage", "dealt", "kills")}
        time_all = sum(p["seconds"] for p in group) or 1
        classes.append(dict(total, kind=k, helper=k == HELPER, players=len(group), compared=len({e[0] for e in common}),
                            dps=share(strength, k), hit=share(hit, k), weapon=sum(p["weapon"] for p in group)/len(group),
                            buffed=sum(p["buffed"] for p in group)/time_all, party=sum(p["party"] for p in group)/time_all,
                            verdict=verdict(share(strength, k), len({e[0] for e in common}), sum(e[2] for e in common)),
                            tiers=[dict(share=share(s, k), players=len({e[0] for kinds in c.values() if len(kinds) > 1 for e in kinds.get(k, [])}))
                                   for c, s, _ in tiers]))
    # Per hunter and class: the distances to the others of the class in the same cells, and who they are.
    distances = {}
    for kinds in cells.values():
        for k, entries in kinds.items():
            for player in {e[0] for e in entries}:
                others = [e for e in entries if e[0] != player]
                if others:
                    rest = median([(v, w) for _, v, w in others])
                    gaps, peers = distances.setdefault((player, k), ([], set()))
                    gaps += [(v-rest, w) for x, v, w in entries if x == player]
                    peers |= {e[0] for e in others}
    owned = {}
    for r in rows:
        owned.setdefault((r["player"], r["kind"]), []).append(r)
    hunters = []
    for p in people:
        own = owned.get((p["player"], p["kind"]), [])
        gaps, peers = distances.get((p["player"], p["kind"]), ([], ()))
        hits, seconds = sum(r["hits"] for r in own), sum(r["seconds"] for r in own)
        hunters.append(dict(p, dps=sum(r["dealt"] for r in own)/seconds if seconds else 0,
                            hit=sum(r["damage"] for r in own)/hits if hits else 0, peers=len(peers),
                            main=max(own, key=lambda r: r["seconds"])["monster_name"] if own else "",
                            share=round(math.exp(average(gaps)), 3) if gaps else None))
    hunters.sort(key=lambda h: (h["share"] is None, h["share"] or 0))
    monsters = {}
    for r in rows:
        m = monsters.setdefault(r["monster"], dict(name=r["monster_name"], level=r["monster_level"], seconds=0, kinds={}))
        m["seconds"] += r["seconds"]
        x = m["kinds"].setdefault(r["kind"], dict(seconds=0, hits=0, damage=0, dealt=0, resets=0))
        for key in ("seconds", "hits", "damage", "dealt"):
            x[key] += r[key]
        x["resets"] += r["reset"]*r["seconds"]
    return dict(status=HUNT_STATUS, seen=data["seen"], lost=data["lost"], errors=data["errors"], hunts=data["hunts"], tiers=TIERS,
                classes=classes, hunters=hunters, skills=data["skills"],
                monsters=sorted(monsters.values(), key=lambda m: -m["seconds"])[:25])


class Panel(http.server.BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        path, _, query = self.path.partition("?")
        query = dict(urllib.parse.parse_qsl(query))
        days, who = query.get("days", "7"), query.get("who", "")
        if self.headers.get("Host") != f"127.0.0.1:{PORT}" or path not in ("/", "/data", "/pve") \
                or days not in ("1", "7", "30") or who not in WHO:
            self.send_error(404)
            return
        try:
            if path == "/pve":
                content, kind = json.dumps(hunting(load_hunts(days, who)), ensure_ascii=False).encode(), "application/json"
            elif path == "/":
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
            threading.Thread(target=collect_hunts, daemon=True).start()
        httpd.serve_forever()
