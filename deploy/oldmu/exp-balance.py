"""EXP balance estimate for the Old MU server (kills and hours per level range and per reset).

Mirrors the server code:
* level table  = GameContext.DefaultExperienceFormula (the live ExperienceFormula is the same)
* exp per kill = AttackableExtensions.CalculateBaseExperience * ExperienceRate * reset multiplier
* PreventExperienceOverflow = true on live: one kill gives at most one level.

Values taken from the live DB on 2026-12-03: ExperienceRate 100, VIP server x1.5,
reset at 350 (+10 per reset, max 400), level after reset 10, ResetExperienceRatePlugIn tiers.
The hunting route below is an assumption (typical spots), the kill rate is a parameter.

Usage: python exp-balance.py [kills per minute, default 10]
"""

import sys

KILLS_PER_MINUTE = float(sys.argv[1]) if len(sys.argv) > 1 else 10.0
RESET_TIERS = [(0, 1), (5, .8), (10, .6), (15, .5), (20, .4), (25, .35), (30, .3), (35, .28), (40, .27), (45, .23), (50, .2)]

# (from character level, map, monster, monster level)
ROUTE = [
    (1, 'Lorencia', 'Budge Dragon', 4), (5, 'Lorencia', 'Bull Fighter', 6), (8, 'Lorencia', 'Hound', 9),
    (11, 'Lorencia', 'Elite Bull Fighter', 12), (14, 'Lorencia', 'Lich', 14), (17, 'Lorencia', 'Giant', 17),
    (20, 'Dungeon', 'Larva', 25), (26, 'Devias', 'Yeti', 30), (32, 'Dungeon', 'Ghost/Hell Hound', 35),
    (38, 'Devias', 'Elite Yeti', 36), (42, 'Atlans', 'Bahamut', 43), (46, 'Atlans', 'Valkyrie', 46),
    (52, 'Lost Tower', 'Poison Shadow', 50), (58, 'Lost Tower', 'Death Cow', 57), (64, 'Lost Tower', 'Devil', 60),
    (70, 'Atlans', 'Great Bahamut', 66), (78, 'Atlans', 'Silver Valkyrie', 68), (84, 'Atlans', 'Lizard King', 70),
    (90, 'Tarkan', 'Mutant', 72), (95, 'Tarkan', 'Bloody Wolf', 76), (100, 'Tarkan', 'Iron Wheel', 80),
    (115, 'Tarkan', 'Beam Knight', 84), (130, 'Icarus', 'Drakan', 86), (160, 'Icarus', 'Alpha Crust', 92),
    (190, 'Icarus', 'Phantom Knight', 96), (220, 'Icarus', 'Great Drakan', 100),
]


def total_exp(level):
    return 0 if level <= 1 else 10 * (level + 8) * (level - 1) ** 2


def base_exp(monster_level, killer_level):
    exp = (monster_level + 25) * monster_level / 3.0
    if killer_level > monster_level + 10:
        exp *= (monster_level + 10) / killer_level
    if monster_level >= 65:
        exp += (monster_level - 64) * (monster_level // 4)
    return max(exp, 0) * 1.25


def monster_level_for(level):
    return [r for r in ROUTE if level >= r[0]][-1][3]


def reset_multiplier(resets):
    return [m for t, m in RESET_TIERS if resets >= t][-1]


def kills(start, end, rate):
    level, exp, count = start, total_exp(start), 0
    while level < end:
        gained = int(base_exp(monster_level_for(level), level) * rate)
        exp = min(exp + gained, total_exp(level + 1))
        if exp == total_exp(level + 1):
            level += 1
        count += 1
    return count


def hours(count):
    return count / KILLS_PER_MINUTE / 60


for rate, name in ((100, 'normal server 100x'), (150, 'VIP server 150x')):
    print(f'== {name}, {KILLS_PER_MINUTE:g} kills/min ==')
    for end in (100, 200, 300, 350, 400):
        k = kills(1, end, rate)
        print(f'  1 -> {end}: {k:6d} kills  {hours(k):5.1f} h')
    total = 0
    for resets in range(55):
        required = min(350 + 10 * resets, 400)
        k = kills(1 if resets == 0 else 10, required, rate * reset_multiplier(resets))
        total += k
        if resets + 1 in (1, 5, 10, 20, 30, 55):
            print(f'  reset #{resets + 1:2d}: {k:6d} kills  {hours(k):5.1f} h   cumulative {hours(total):6.0f} h')
