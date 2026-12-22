"""Run with python -B test_watcher.py. Test tables never enter the live schema."""
import json
import unittest
import uuid
import watcher as w


def sample():
    def side(line):
        return dict(profile=dict(id=str(line), line=line, bot=False, level=400, reset=10,
                                 hp=100, maxHp=100, sd=20, maxSd=20, buffs=[], build=[5, 3, 2, 1, 0],
                                 gear=[dict(slot=0, level=9, excellent=[1], ancient=False, number=20),
                                       dict(slot=2, level=9, excellent=[], ancient=False, number=5)]),
                    skills={"3": dict(hits=1, misses=0, hp=100, sd=20, critical=1, excellent=0)})
    return dict(id=str(uuid.uuid4()), start="2026-12-19T09:00:00Z", end="2026-12-19T09:00:05Z",
                mode="open", group=False, assisted=False, reason="kill", winner=0,
                sides=[side(4), side(8)], server=1, version="test")


class TestReceiver(unittest.TestCase):
    def test_flags(self):
        f = w.summarize(sample())
        self.assertEqual(f["flags"], [])
        self.assertEqual(f["seconds"], 5)
        self.assertEqual(f["sides"][0]["damage"], 120)
        f["group"] = True
        f["sides"][1]["profile"]["reset"] = 20
        self.assertEqual(w.classify(f), ["group", "progress"])

    def test_oneway_only_open(self):
        f = sample()
        f["sides"][1]["skills"] = {}
        self.assertIn("oneway", w.classify(f))
        f["mode"] = "duel"
        f["reason"] = "score"
        self.assertEqual(w.classify(f), [])

    def test_gear_common_slots(self):
        f = sample()
        # MG wears no helmet: the missing slot alone must not count as a gear advantage.
        f["sides"][1]["profile"]["gear"] = f["sides"][1]["profile"]["gear"][:1]
        self.assertEqual(w.classify(f), [])
        f["sides"][1]["profile"]["gear"][0]["level"] = 4
        self.assertEqual(w.classify(f), ["gear"])

    def test_buff_source(self):
        f = sample()
        f["sides"][0]["profile"]["buffs"] = [dict(id=4, external=False)]
        self.assertEqual(w.classify(f), [])
        f["sides"][1]["profile"]["buffs"] = [dict(id=1, external=True)]
        self.assertEqual(w.classify(f), ["buffs"])
        f["sides"][1]["profile"]["buffs"] = [4]
        self.assertEqual(w.classify(f), ["buffs"])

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
            self.assertEqual(w.classify(fight), [])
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
