"""Run with python -B test_watcher.py. Test tables never enter the live schema."""
import copy
import json
import random
import unittest
import uuid
import watcher as w


SETS = {0: (22, 5, 11, 4), 4: (21, 0, 20, 5), 8: (24, 4, 20, 3), 12: (23, 5, 11, 6)}


def profile(line, reset=10, level=11):
    """A fighter with the best set of the Kundun boxes and second wings, all points spent."""
    armor, group, weapon, wings = SETS[line]
    base, per_level, per_reset = w.POINTS[line]
    gear = [dict(slot=0, group=group, number=weapon), dict(slot=7, group=12, number=wings)]
    gear += [dict(slot=s, group=s+5, number=armor) for s in range(2, 7) if s != 2 or line != 12]
    return dict(id=str(line), line=line, bot=False, level=400, reset=reset, hp=100, maxHp=100, sd=900, maxSd=900, buffs=[],
                build=[base + per_level*399 + per_reset*reset, 0, 0, 0, 0],
                gear=[dict(i, level=level, excellent=[1], ancient=False) for i in gear])


def chance(a, b):
    return 1 / (1 + w.math.exp(-sum(w.edges(a, b).values())))


def sample():
    def side(line):
        return dict(profile=profile(line),
                    skills={"3": dict(hits=1, misses=0, hp=100, sd=20, critical=1, excellent=0)})
    return dict(id=str(uuid.uuid4()), start="2026-12-19T09:00:00Z", end="2026-12-19T09:00:05Z",
                mode="open", group=False, assisted=False, reason="kill", winner=0,
                sides=[side(4), side(8)], server=1, version="test")


def flags(f):
    return w.summarize(copy.deepcopy(f))["flags"]


# Class line, whether it's an energy build, and the damage compared to the average class.
HUNTERS = {"SM": (0, True, 0.6), "BK": (4, False, 1.1), "ELF AGI": (8, False, 1), "MG STR": (12, False, 1.15), "MG ENE": (12, True, 1.2)}
MONSTERS = {304: ("Witch Queen", 94, 1), 60: ("Bloody Wolf", 76, 1.6), 72: ("Phantom Knight", 96, 0.8)}


def hunt(name, line, energy, factor, reset, monsters, seconds=600):
    """A hunt in which the damage follows from the class, the resets and the monster."""
    p = profile(line, reset)
    p.update(id=name, build=[100, 200, 100, 5000, 0] if energy else [5000, 4000, 100, 60, 0])
    prey = {}
    for number in monsters:
        title, level, soft = MONSTERS[number]
        hits = seconds*2 // len(monsters)
        damage = hits * factor * soft * (400+100*reset)**w.GROWTH
        prey[str(number)] = dict(name=title, level=level, hits=hits, misses=hits//20, damage=damage, dealt=damage*0.9, kills=hits//10)
    total = dict(name="Attack", hits=100, misses=5, critical=10, excellent=5, damage=1000, dealt=900)
    return dict(id=str(uuid.uuid4()), start="2026-12-30T09:00:00Z", end=w.dt.datetime.now(w.dt.timezone.utc).isoformat(), name=name, map=33,
                party=False, event=False, offline=False, damageBuff=False, seconds=seconds, profile=p, monsters=prey, skills={"0": total})


def hunts():
    """Six hunters of each class with different resets, who don't all hunt the same monsters. One BK is far weaker than the others."""
    chance_ = random.Random(7)
    result = []
    for kind, (line, energy, factor) in HUNTERS.items():
        for i in range(6):
            weak = 0.4 if (kind, i) == ("BK", 3) else 1
            for _ in range(3):
                result.append(hunt(f"{kind} {i}", line, energy, factor*weak*chance_.uniform(0.95, 1.05), chance_.choice((1, 4, 8, 9)),
                                   chance_.sample(sorted(MONSTERS), 2)))
    return result


def stored(items, query, repeat=1):
    """Runs a query on hunts which exist only in temporary tables."""
    batch = dict(session=str(uuid.uuid4()), items=[dict(seq=i+1, fight=h) for i, h in enumerate(items)], lost=2, errors=1, latest=len(items))
    insert, _, pos = w.hunt_transaction(batch, w.EMPTY, 0)
    assert pos == len(items)
    return SQL("SET search_path=pg_temp;" + w.SCHEMA.replace("CREATE TABLE", "CREATE TEMP TABLE") + insert*repeat + query)


SQL = w.sql


class TestHunts(unittest.TestCase):
    def load(self, items, days=7, who=""):
        w.sql = lambda query: stored(items, query, 2)
        try:
            return w.load_hunts(days, who)
        finally:
            w.sql = SQL

    def test_weak_class_and_hunter(self):
        result = w.hunting(self.load(hunts()))
        classes = {c["kind"]: c for c in result["classes"]}
        self.assertEqual(sorted(classes), sorted(HUNTERS))
        self.assertEqual({k: c["verdict"] for k, c in classes.items() if c["verdict"] != "ok"}, {"SM": "weak"})
        # The average is the geometric one of the five classes; the weak BK doesn't lower his class.
        middle = w.math.prod(f for *_, f in HUNTERS.values())**0.2
        for kind in HUNTERS:
            self.assertAlmostEqual(classes[kind]["dps"], HUNTERS[kind][2]/middle, delta=0.06)
            self.assertAlmostEqual(classes[kind]["hit"], HUNTERS[kind][2]/middle, delta=0.06)
        weakest = result["hunters"][0]
        self.assertEqual(weakest["name"], "BK 3")
        self.assertAlmostEqual(weakest["share"], 0.4, delta=0.05)
        self.assertGreater(result["hunters"][1]["share"], 0.85)
        self.assertEqual((result["hunts"], result["lost"], result["errors"]), (90, 2, 1))
        self.assertAlmostEqual(sum(c["seconds"] for c in result["classes"]), 90*600, delta=1)

    def test_small_or_no_comparison(self):
        def verdicts(items):
            return {c["kind"]: c["verdict"] for c in w.hunting(self.load(items))["classes"]}
        self.assertEqual(w.hunting(self.load([]))["classes"], [])
        alone = [hunt(f"SM {i}", 0, True, 1, 5, [304]) for i in range(5)]
        self.assertEqual(verdicts(alone), {"SM": "none"})
        # Another monster, and another group of resets.
        apart = alone + [hunt("BK", 4, False, 3, 5, [60]), hunt("ELF", 8, False, 3, 30, [304])]
        self.assertEqual(set(verdicts(apart).values()), {"none"})
        self.assertEqual(verdicts(alone + [hunt("BK", 4, False, 3, 5, [304])])["BK"], "small")

    def test_helper_is_no_measure(self):
        group = [hunt(f"{k} {i}", *HUNTERS[k], 5, [304]) for k in ("BK", "MG STR") for i in range(4)]
        before = w.hunting(self.load(group))["classes"]
        after = {c["kind"]: c for c in w.hunting(self.load(group + [hunt(f"ENE {i}", 8, True, 0.05, 5, [304]) for i in range(4)]))["classes"]}
        self.assertTrue(after["ELF ENE"]["helper"])
        self.assertEqual([after[c["kind"]]["dps"] for c in before], [c["dps"] for c in before])

    def test_filters(self):
        items = hunts()[:4]
        items[0]["party"] = items[1]["offline"] = items[2]["event"] = True
        items[3]["profile"]["bot"] = True
        for who, count in (("", 3), ("solo", 2), ("party", 1), ("online", 2), ("offline", 1), ("event", 1)):
            self.assertEqual(self.load(items, who=who)["hunts"], count, who)
        items[0]["end"] = "2026-01-01T00:00:00Z"
        self.assertEqual(self.load(items)["hunts"], 2)

    def test_archive(self):
        result = stored(hunts()[:3], "UPDATE hunt SET ended=now()-interval '31 days' WHERE seq=1;" + w.ARCHIVE +
                        "SELECT count(*) FROM hunt; SELECT count(DISTINCT hunt) FROM prey;")
        self.assertEqual(result.splitlines(), ["2", "2"])


class TestReceiver(unittest.TestCase):
    def test_flags(self):
        f = w.summarize(sample())
        self.assertEqual(f["flags"], [])
        self.assertEqual(f["seconds"], 5)
        self.assertEqual(f["sides"][0]["damage"], 120)
        f["group"] = True
        f["sides"][1]["profile"] = profile(8, 20)
        self.assertEqual(flags(f), ["group", "unequal"])

    def test_oneway_only_open(self):
        f = sample()
        f["sides"][1]["skills"] = {}
        self.assertIn("oneway", flags(f))
        f["mode"] = "duel"
        f["reason"] = "score"
        self.assertEqual(flags(f), [])

    def test_equal_classes(self):
        # The best sets of all classes count the same, although their numbers differ (and MG wears no helmet).
        for a in SETS:
            for b in SETS:
                self.assertAlmostEqual(chance(profile(a), profile(b)), 0.5, 2)

    def test_reset(self):
        # One reset is a tenth of the points at 7 resets, but nearly nothing at 55.
        self.assertGreater(chance(profile(4, 7), profile(8, 6)), 0.75)
        self.assertLess(chance(profile(4, 55), profile(8, 54)), 0.6)
        unspent = profile(8)
        unspent["build"][0] *= 0.8
        self.assertGreater(chance(profile(4), unspent), 0.75)

    def test_equipment(self):
        for change in (dict(level=13), dict(excellent=[1, 2, 3])):
            better = profile(4)
            better["gear"] = [dict(i, **change) for i in better["gear"]]
            self.assertGreater(chance(better, profile(8)), 0.65)
            self.assertAlmostEqual(chance(better, profile(8)) + chance(profile(8), better), 1, 2)
        for slot in (0, 3, 7):
            worse = profile(8)
            worse["gear"] = [i for i in worse["gear"] if i["slot"] != slot]
            self.assertGreater(chance(profile(4), worse), 0.6 if slot == 3 else 0.75, slot)
        leather = profile(8)
        leather["gear"] = [dict(i, number=10) if 2 <= i["slot"] <= 6 else i for i in leather["gear"]]
        self.assertGreater(chance(profile(4), leather), 0.7)

    def test_start(self):
        f = sample()
        # Both start equally wounded: fair as long as at least half of the life is left.
        for side in f["sides"]:
            side["profile"].update(hp=70, sd=630)
        self.assertEqual(flags(f), [])
        f["sides"][0]["profile"].update(hp=100, sd=900)
        self.assertEqual(flags(f), ["unequal"])
        f["sides"][1]["profile"].update(hp=100, sd=0)
        self.assertEqual(flags(f), ["start", "unequal"])

    def test_offset(self):
        # Two resets less against much better items: about even, but nothing which counts as equal conditions.
        f = sample()
        f["sides"][0]["profile"] = profile(4, 7)
        f["sides"][1]["profile"] = profile(8, 5)
        for item in f["sides"][1]["profile"]["gear"]:
            item["excellent"] = [1, 2, 3, 4]
        self.assertLess(abs(w.summarize(copy.deepcopy(f))["chance"]-0.5), 0.25)
        self.assertIn("offset", flags(f))

    def test_unknown_gear(self):
        # An item which isn't in the table must neither stop the panel nor count as a fair fight.
        for index, number in ((0, None), (0, 99), (1, None), (1, 99), (2, None), (2, 99)):
            f = sample()
            f["sides"][0]["profile"]["gear"][index]["number"] = number
            self.assertIn("unknown", flags(f), (index, number))
        f = sample()
        f["sides"][0]["profile"]["line"] = 16
        self.assertIn("unknown", flags(f))
        f = sample()
        f["sides"][1]["profile"]["gear"].append(dict(slot=1, group=4, number=15, level=0, excellent=[], ancient=False))
        self.assertEqual(flags(f), [])
        f = sample()
        for item in f["sides"][0]["profile"]["gear"]:
            item["ancient"] = True
        self.assertIn("ancient", flags(f))

    def test_buff_source(self):
        f = sample()
        f["sides"][0]["profile"]["buffs"] = [dict(id=4, external=False)]
        self.assertEqual(flags(f), [])
        f["sides"][1]["profile"]["buffs"] = [dict(id=1, external=True)]
        self.assertEqual(flags(f), ["buffs"])
        f["sides"][1]["profile"]["buffs"] = [4]
        self.assertEqual(flags(f), ["buffs"])

    def test_reflect_and_partial(self):
        f = sample()
        f["partial"] = True
        f["sides"][0]["skills"]["-1"] = dict(hits=1, misses=0, hp=50, sd=0, critical=0, excellent=0)
        f = w.summarize(f)
        self.assertEqual(f["sides"][0]["damage"], 120)
        self.assertEqual(f["sides"][0]["reflect"], 50)
        self.assertEqual(f["flags"], ["partial"])

    def test_replay(self):
        batch = dict(session=str(uuid.uuid4()), items=[dict(seq=3, fight=sample())], lost=2, errors=5, latest=3)
        query, session, pos = w.transaction(batch, w.EMPTY, 0, False)
        self.assertEqual(pos, 3)
        self.assertEqual(session, batch["session"])
        schema = w.SCHEMA.replace("CREATE TABLE", "CREATE TEMP TABLE")
        result = w.sql("SET search_path=pg_temp;" + schema + query + query +
                       "SELECT count(*),max(body->>'mode') FROM pg_temp.fight;"
                       "SELECT pos,lost,gaps,errors FROM pg_temp.stream; SHOW data_directory;")
        self.assertEqual(result.replace("\\", "/").lower().splitlines(),
                         ["1|open", "3|2|2|5", "e:/oldmu/pvpwatcher/postgres"])


    def test_combo_optional(self):
        # Records of servers before the combo tracking lack the fields; both kinds pass and keep their flags.
        f = sample()
        f["sides"][0]["profile"]["canCombo"] = True
        f["sides"][0]["combo"] = dict(completed=2, wrongSkill=1, restarted=0, tooLate=0, comboSkills=6, otherSkills=3)
        f["sides"][1]["combo"] = None
        for fight in (f, sample()):
            batch = dict(session=str(uuid.uuid4()), items=[dict(seq=1, fight=fight)], lost=0, latest=1)
            w.transaction(batch, w.EMPTY, 0, False)
            self.assertEqual(flags(fight), [])
        self.assertEqual(w.summarize(f)["sides"][0]["combo"]["completed"], 2)

    def test_retention(self):
        batch = dict(session=str(uuid.uuid4()), items=[dict(seq=1, fight=sample())], lost=0, latest=1)
        query, _, _ = w.transaction(batch, w.EMPTY, 0, False)
        schema = w.SCHEMA.replace("CREATE TABLE", "CREATE TEMP TABLE")
        result = w.sql("SET search_path=pg_temp;" + schema + query +
                       "UPDATE pg_temp.fight SET ended=now()-interval '31 days';" +
                       w.ARCHIVE + w.ARCHIVE +
                       "SELECT count(*) FROM pg_temp.fight; SELECT sum(n) FROM pg_temp.daily;")
        self.assertEqual(result.splitlines(), ["0", "1"])


if __name__ == "__main__":
    unittest.main()
