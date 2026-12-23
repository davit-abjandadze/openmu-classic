"""Run with python -B test_watcher.py. Test tables never enter the live schema."""
import copy
import json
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
