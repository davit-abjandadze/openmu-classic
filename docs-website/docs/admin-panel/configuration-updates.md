---
title: Configuration updates
sidebar_position: 3
description: Apply the configuration data updates which ship with new OpenMU versions.
---

# Configuration updates

**Navigation:** *System → Updates* — route `/config-updates`

OpenMU is under active development, and new versions regularly bring changes to
the **game configuration data**: a corrected monster stat, a new drop item group,
a new plugin configuration, a fixed quest.

Your database keeps the configuration you initialized (and possibly customized),
so those changes cannot simply be applied by updating the software. Instead they
come as *configuration updates*, which you apply here.

The navigation menu shows a badge with the number of available updates, so you
notice them after an upgrade. While the *System* group is collapsed, the badge
is shown beside *System*.

## Applying updates

The page lists every update which has not been applied to your database yet, with
its description. An update can also reappear with a new version (shown as
`v1 → v2`) when a previously installed update was extended — applying it brings
your database to the current state without duplicating anything.

* **Mandatory updates** are always applied and cannot be deselected — the server
  requires them.
* **Optional updates** can be selected or deselected individually, which lets you
  keep your own customizations where an update would overwrite them.

After the run, each update is marked as applied or, when something went wrong,
as failed.

Classic servers get 25 Arena farm spots with **Classic: farm spots** v4. Each
spot spawns eight monsters. The paths around the pens start with Atlans monsters
and progress through Tarkan and Icarus. The right path and bottom strip also have
spots, with space left around Hell Maine.

**Classic: open Aida** opens the map with farm spots, NPCs and one Hell Maine at
108/147. It has the same prizes, respawn time and hit limit as the one in the
Arena, and the area around it is a PvP spot. The limit per hit and the other PvP
spots, which you may have changed, stay as they are.

**Classic: open Aida 2** opens the second part of the map Aida: the warp window
offers it, 35 farm spots are added there, and the monsters Bloody Orc, Bloody
Death Rider, Bloody Golem and Bloody Witch Queen (level 114 to 120) are activated.
They drop the same items as their counterparts in the first part. The plugin
**Drop levels of monsters** does that: without it, monsters of this level would
drop much higher items. The spawns of the first part stay as they are.

**Classic: high sets only from the red monsters of Aida 2** takes the excellent high
sets (Storm Crow to Red Spirit) from the monsters of the first part of Aida; only the
four Bloody monsters of Aida 2 still drop them. It puts Hell Maine back at 108/147 if it
was removed, and sets the Move Range of all monsters of Aida to 0. No other spawn is
added or changed.

**Classic: Jewel of Chaos from high monsters** lets monsters above level 66 drop the
Jewel of Chaos, too, by removing its maximum drop level. The chance of the common jewel
drop stays the same and is shared by one more item at these monsters.

**Classic: jewels for Renas** lets the Golden Archer in Devias give a Jewel of Bless,
Soul or Chaos for every 10 registered Renas. The zen for each Rena and the rules of
other NPCs stay as they are. See [Item registration](../server-features/item-registration.md).

**Classic: faster monsters in Devil Square and Blood Castle** lets killed monsters
come back after 3 seconds in the Devil Square and after 5 seconds in the Blood
Castle, and puts 50 instead of 35 monsters of each kind into the waves of the Devil
Square (for three players; the number is scaled by the players in the room). The
same monsters on other maps and all other settings of the events stay as they are.

**Classic: more experience up to 15 resets** sets the multipliers of the plugin
which reduces the experience by resets: 3 below 5 resets, 1.6 below 10 and 0.9
below 15. Before, they were 1, 0.8 and 0.6. The multipliers from 15 resets on
stay as they are.

**Classic: more experience up to 25 resets** extends it: 0.75 below 20 and 0.6 below
25 resets. Before, they were 0.5 and 0.4. The multipliers from 25 resets on stay as
they are.

**Classic: more experience only up to 15 resets** takes that back: 0.5 from 15 and 0.4
from 20 resets on. Multipliers which were changed by hand are kept.

**Classic: at most 100 monsters in the Devil Square** limits the factor by which the
number of players scales the monsters of the Devil Square to 1, so that four or more
players get as many monsters as three. All other settings of the event stay as they are.

**Classic: leftovers of removed content** deactivates the Raklion event, whose
maps are removed, and deletes the configurations of two classic updates which
don't exist anymore. Before, each start logged two `Unknown plugin type`
warnings and a warning that Selupan isn't configured.

**Classic: buffs on other players** undoes an earlier restriction of the classic
data: Soul Barrier can be cast on party members, Greater Defense and Greater
Damage on any player, and Swell Life affects the whole party again.

:::warning[A restart is required]
The updates take effect after a restart of the server process. Until then, the
running server still works with the configuration it loaded at startup.
:::

Some updates are required before the game servers can run. For example, a game
server doesn't start without the item price definitions, which the update *Add
item price definitions* adds to databases from before they existed. Otherwise
it would sell special items like jewels at the price of equipment. The same goes
for the item stat profiles with the item formulas, which the update *Add item
stat profiles* adds. The game server logs the reason and stays stopped, while
the admin panel keeps running, so you can apply the update here. Then use
**Reload configuration and restart all game servers** on the
[Servers page](servers.md), or restart the server process.

## At startup

The all-in-one server applies the pending mandatory updates itself when it
starts, right after the database schema update, so the game servers don't start
without the data they require. It lists the updates in the console and handles
them like the schema update:

* With *Auto update schema* enabled in the
  [System configuration](game-configuration.md#system), it applies them
  automatically.
* Otherwise, it asks whether to apply them. If you decline, or the console can't
  be read, the server doesn't start.

The start leaves out the optional updates, so they never prevent it; they stay
listed here for you to decide. It also leaves out a mandatory update which
depends on an optional update you haven't applied, or on an update which isn't
available, e.g. a disabled one. In a distributed deployment, the processes don't
apply updates; apply them here.

## On a new database

A new database already contains the changes of OpenMU's own updates, because the
initialization creates the current configuration. It therefore marks them as
applied, and this page starts empty.

Plugins can bring configuration updates too, for example one which adds the
plugin's own item. Their changes are not part of OpenMU's initialization, so such
an update declares `RunsOnNewDatabase`, and a new database applies it right away,
after the updates it depends on. On an existing database it is listed here like
any other update.

An optional update of that kind is not applied on a new database: it is listed
here as pending, as on an existing database, so you decide whether to apply it.
The same goes for the updates which would be applied and depend on it. Their
dependencies are checked when you apply them, so an optional plugin update with a
missing dependency doesn't stop the creation of a new database.

## Preconditions

If the database is not installed yet, or a schema update is pending, this page
refers you to the [Setup page](setup.md) first — configuration updates are
applied on top of a current schema.

## Good practice

* Take a backup of your PostgreSQL database before applying updates to a server
  which has players on it.
* Read the descriptions. If an update touches something you customized (drop
  rates, monster stats), you may want to deselect it and merge the change
  yourself in the [game configuration](game-configuration.md).
* Apply updates during a maintenance window, since a restart is needed anyway.
