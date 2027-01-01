---
title: Accounts
sidebar_position: 5
description: Search, create, ban and edit player accounts.
---

# Accounts

**Navigation:** *Accounts* — route `/accounts`

The account list shows all accounts ordered by login name, with their state and
e-mail address.

## Searching

The search box above the list filters by login name. The list is paged and
loaded on demand, so it stays usable with a large number of accounts.

## Creating an account

The **Create** button at the bottom opens a dialog which asks for the login name,
the password and (optionally) an e-mail address. The password is hashed by the
server — you never store it in plain text.

This is mainly useful for creating a game master account or a test account on a
server which does not offer registration.

## Account states

The state of an account decides how it is treated when it logs in:

| State | Meaning |
|---|---|
| `Normal` | A normal player account |
| `Spectator` | Invisible to players and monsters |
| `GameMaster` | A game master account — this is what unlocks the game master [chat commands](chat-commands.md) |
| `GameMasterInvisible` | Game master, invisible to players and monsters |
| `Banned` | Permanently banned; the account cannot log in |
| `TemporarilyBanned` | Temporarily banned |

## Banning a player

To ban an account, open it with **Edit** and set its **state** to `Banned` (or
`TemporarilyBanned`), then save.

If the player is currently online, the ban does not kick them by itself — use the
[Online accounts](online-accounts.md) page to disconnect them.

## Editing an account

**Edit** opens the generic edit page of the account. From there you reach
everything that belongs to it: the characters with their stats, inventory and
skills, the vault, and the account's settings.

:::warning[Technical view]
This is the [generic edit page](game-configuration.md#the-generic-edit-pages),
i.e. a direct view of the data model. It is powerful and it is easy to create
inconsistent data with it.
:::

### Creating a character

**Create** below the characters of an account asks only for the **name** and the
**character class**. The character is then set up with the same data as one which
a player creates in the game:

* it gets the stat attributes of its class (level, strength, agility, …) with
  their start values,
* it starts on the home map of its class, at a random spawn position,
* it gets an inventory and the default key configuration,
* it takes the first free character slot of the account,
* the active *Character created* [plugins](plugins.md) run, which give it e.g.
  the initial items and skills of its class, like a weapon or the arrows of an
  elf. These are the same plugins with the same configuration as in the game,
  so deactivating one on the plugins page affects both.

The name has to match the **character name regex** of the
[game configuration](game-configuration.md). The admin panel can create
characters of every class, including the ones which can't be created in the game
(e.g. a second class or a locked class). An account which already has the
maximum number of characters can't get another one.

Everything else, e.g. the level, the stats or more items, can be edited on the
edit page of the character afterwards.

### Editing skills and the master skill tree

The **Learned Skills** of a character are split into two parts:

* The **regular skills** are listed with a **Remove** button each. **Add Skill**
  offers the skills which the character class can learn.
* The **master skill tree** looks like the one in the game: one column per master
  skill root and one row per rank. Enter the level of a master skill in its
  field — `0` removes it. A level is limited to the range the skill allows.

Below each master skill name you see the skills it requires (`↑`). Like in the
game, a master skill needs its required skills and a skill of the previous rank
at level 10 or higher. Skills whose requirements are not met yet are dimmed; a
skill which has a level although its requirements are not met gets a red dashed
border. The admin panel doesn't prevent this, so you can fix inconsistent data
in any order.

Changing a level by hand does not change the character's **Master Level Up
Points**. **Reset Master Skill Tree** removes all master skills after a
confirmation and adds the spent points (the sum of all master skill levels) back
to the master level up points, so the player can distribute them again.

All changes are stored when you save the page.

### Granting cash shop coins

**Coins** next to an account opens its [cash shop](../server-features/cash-shop.md)
coins: the balances of **WCoin (C)**, **WCoin (P)** and **Goblin Points**, and the
latest grants. Below the balances you grant coins to the account; a negative
amount takes coins again, but never below zero. It needs the administrator role.
API keys with the cash shop role grant coins through the
[API](authentication.md#granting-cash-shop-coins) instead.

A grant doesn't change the balance right away, it's *pending* until the game
server applies it — the next time the player opens the cash shop, even when the
player is online. That's why the balances can't be edited directly: the game
server keeps the account of an online player in memory and would overwrite such a
change.

### Granting attributes for a limited time (e.g. VIP)

The **Attribute Grants** of an account add a value to an attribute, optionally
until a point in time (**Valid Until**, in UTC; empty means forever). Use them
for things like a VIP status which a player bought for 30 days:

* While a grant is valid, its value is added to the attribute of every character
  of the account. If the attribute is used by the
  [game configuration](game-configuration.md), e.g. as an experience or drop
  bonus, the bonus applies. Several grants of the same attribute add up.
* Grants count for the
  [join requirements](servers.md#restricting-who-can-join-a-game-server) of game
  servers, e.g. of a VIP server.
* When a grant expires while the character is in the game, its value is removed
  at that moment.

Change the grants while the player is offline: the game server keeps the account
of an online player in memory and would overwrite the change when it saves the
account.

#### Giving VIP

**VIP** next to an account shows whether it's a VIP and until when. There you
give or extend the VIP status by a number of days, or end it. Both need the
operator role and a reason, which is recorded in the
[audit history](audit-history.md). The page manages grants of the **Is VIP**
attribute, so you don't have to edit them by hand:

* If the account is a VIP, the days are added to the end of its VIP status. If
  its VIP status is expired, or it never had one, the days count from now.
  Granting VIP again extends the existing grant instead of adding a second one,
  which would raise the VIP level.
* **End VIP** sets the end of the VIP status to now. When the player tries to
  join a VIP server afterwards, the game client says that the subscription is
  over.
* The account has to be offline, for the reason above. Disconnect the player
  first if needed.

While the plugin **VIP icon** is active, the players of a VIP account see a golden
medal next to their effects in the game, with the time until the VIP status ends.
It appears when the character enters the game the next time. If more than 49 days
are left, the medal has no time.

VIP accounts can gain more experience: activate the plugin **VIP Experience** and
set its **Multiplier** (1.5 by default). The bonus applies to all characters of
the account on every game server, on top of the experience rate of the server.
So don't raise the rate of a server which only VIP accounts can join for the
same reason, otherwise they get both.

Agents use the `accounts_grant_vip` and `accounts_revoke_vip` tools for the same.

A donation website rewards a paid donation with `POST /api/donations/vip`
(`characterName`, `days`, `reference`), which needs a key with the
[cash shop role](authentication.md). It works like **VIP** above, but finds the
account by the name of one of its characters, because donors know that rather
than their login. It answers `409` while the account is online; the website
sends it again later. The website keeps track of which donations it already
rewarded, so it must not send the same donation twice.

`POST /api/donations/legend` (`characterName`, `days`, `vipDays`, `reference`)
does the same for the [Legend status](chat-commands.md#legend-legend), which has
only visible benefits. A package can contain VIP days as well (`vipDays`, `0` for
none); both are given at once or not at all. The rankings
(`GET /api/rankings/characters` and `GET /api/rankings/pvp`) mark the characters
of such accounts with `legend`. To end the status early, change the end of the
**Is Legend** grant of the account.

`POST /api/donations/pve-buff` takes the same values and gives the PvE buff: the
characters of the account deal 100% more damage to monsters and bosses, have
100% more defense against them and take 20% less damage from them. It changes
nothing between players and rests in Devil Square, Blood Castle, Chaos Castle
and the other mini games. The maximum damage
of **Boss damage by resets** still applies, and what the buff adds to a hit on a
boss doesn't count for its drop. The character sees an icon with the remaining
time. The factors are in the configuration of the plugin **PvE buff**, and the
end of the status is in the **Has PvE Buff** grant of the account.

`POST /api/donations/inventory-extensions` (`characterName`, `count`,
`reference`) rewards a donation like that many used Magic Backpacks: it unlocks
inventory extensions of the character, up to the maximum of four. A character
which can't take all of them gets none (`400`), so an order is rewarded
completely or not at all. The number of unlocked extensions is part of
`GET /api/characters/{name}` (`inventoryExtensions`,
`maximumInventoryExtensions`), so a website can refuse such an order before it's
paid.

`POST /api/donations/vault-expansion` (`loginName`, `reference`) gives the
account the second page of the vault, like a used Vault Expansion Certificate. A
vault can be extended only once, so it's refused (`400`) for an account which
has it already.

`POST /api/donations/farm-return` (`loginName`, `reference`) unlocks the
[return to the hunting ground](../server-features/farm-return.md) for all
characters of the account, without an end. It's refused (`400`) for an account
which has it already. After the player signed in, `POST /api/accounts/{account}/own`
tells whether the account has it (`hasFarmReturn`), so a website can refuse the order
before it's paid. To take it away, delete the **Farm Return** grant of the account.

`POST /api/donations/rename` (`loginName`, `characterName`, `newName`,
`reference`) gives a character another name. The login has to be the one of the
character's account, because only the owner may change its name: the website has
to let the donor sign in first. The rules of the character creation apply to the
new name; it's refused (`400`) if it isn't allowed or if another character has it,
also in other upper and lower case. Guild, friends and letters stay. Before the
payment, `GET /api/characters/{newName}/availability?current={name}` tells whether
the character can get the name (`valid`, `available`).

The **Attributes** of the account, in contrast, are permanent values and
can't expire.

### Changing a password

Passwords are stored as a hash, so they cannot be read back. To give a player a
new password, use the account edit page and set a new password there.

## Deleting accounts

Accounts can be deleted from the generic edit page. Consider banning instead —
a banned account keeps the character names reserved and keeps the history of what
happened on your server.
