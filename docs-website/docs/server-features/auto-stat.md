---
title: Auto stat
sidebar_label: Auto stat
sidebar_position: 7
description: Players choose percentages once, and their level up points are spent by them automatically, also after a reset.
---

With the chat command `/autostat`, players choose once how their level up points
are spent. From then on nobody has to add them by hand after every reset.

| Command | Effect |
|---|---|
| `/autostat 50 30 20 0` | 50 % strength, 30 % agility, 20 % vitality, 0 % energy. A fifth number is the leadership. The numbers must add up to 100. |
| `/autostat` | Shows the current setting. |
| `/autostat off` | The player spends the points by hand again. |

## When points are spent

* **At once**: the free points of the character, when the command is entered.
  During an event the command is refused if there are free points, like `/add`.
* **Every level**: the points of that level. Points which were left before stay
  free, e.g. the ones of `/resetstats`; the command spends them again.
* **Every reset**: all points, before the character enters the game again.

The percentages apply to all points which were added to the stats, not to the
points of a single level. So the few points of one level aren't rounded away: a
level may add all its points to one stat, and the stats still reach the
percentages. When a stat is at its maximum, its share goes to the others.

## Where it's saved

The setting belongs to the character (`AutoStatPercentages`, five numbers
separated by spaces) and can be seen and changed in the admin panel. An empty or
invalid value means that the player spends the points.

Deactivating the plugin **Auto stat chat command** removes the command, but the
settings which players already saved keep working.
