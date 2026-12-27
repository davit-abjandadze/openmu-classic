import unittest
import simulator as sim


class SimulatorTests(unittest.TestCase):
    params = dict(pair='all', reset=5, gear=5, count=10, buffs=0, potions=1)

    def test_schedule(self):
        jobs = sim.schedule(self.params)
        self.assertEqual(sum(job['N'] for job in jobs), 100)
        for left, right in zip(jobs[::2], jobs[1::2]):
            self.assertEqual((left['A'], left['B'], left['N']), (right['B'], right['A'], right['N']))

    def test_invalid(self):
        for bad in (dict(count=True), dict(reset=-1), dict(pair='BK-DL'), dict(path='test'), dict(buffs=2)):
            with self.assertRaises(ValueError):
                sim.schedule(self.params | bad)

    def test_winner_by_class(self):
        rows = [dict(tag='BK-SM', winner=w, seconds=t) for w,t in [('SM', 8), ('BK', 4), (None, 120)]]
        self.assertEqual(sim.summarize(rows), [dict(pair='BK-SM', wins=1, losses=1, draws=1, median=6)])


if __name__ == '__main__':
    unittest.main()
