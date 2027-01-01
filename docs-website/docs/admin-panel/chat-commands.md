---
title: Chat commands
sidebar_position: 9
description: The in-game commands, their parameters and who is allowed to use them.
---

# Chat commands

**Navigation:** *Configuration → Chat commands* — route `/chat-commands`

Chat commands are the commands players and game masters type into the in-game
chat, e.g. `/post` or `/trade`. Each of them is a plugin, and this page is both
their documentation and their switchboard.

## The list

| Column | Meaning |
|---|---|
| Command | The command itself, e.g. `/post` |
| Description | Its name and what it does |
| Usage | The usage string, plus an expandable table of the parameters |
| Minimum character status | Whether a `Normal` player may use it, or only a `GameMaster` |
| Action | Activate/Deactivate and, if available, the command's configuration |

The parameter table of a command shows, for each parameter, its name, short name,
type, whether it is required, and the valid values it accepts.

Above the list you can filter by command text and by minimum character status —
filtering by `GameMaster` gives you the list of admin commands your game masters
have available.

## Activating and deactivating

Use **Deactivate** to remove a command from your server, and **Activate** to
bring it back. This is the place to switch off a command which does not fit your
server's rules.

## Who is a game master?

A command with the minimum character status `GameMaster` only works for accounts
whose state is `GameMaster` or `GameMasterInvisible`. You set that state on the
[Accounts page](accounts.md).

On a freshly initialized Season 6 database with test accounts, `testgm` and
`testgm2` are game master accounts — see
[Test accounts](../getting-started/test-accounts.md).

## Configuration

Players using `/offlevel` can enable **PvP Counterattack** in MU Helper before
starting the offline session. The character then responds to nearby attackers
when the server's PvP rules allow self-defense. Other players in the area
are spared. While the online MU Helper is running, its attacks cannot
damage players; only the attacks which its user aims at a player himself (e.g. with Ctrl) do.

An offline session picks up items only for accounts with VIP status; Zen is picked up for
everyone, because the session costs Zen. You can change it with *Offline item pickup only for
VIP* in the configuration of the MU Helper [plugin](plugins.md).

The running sessions are saved in a file, so they go on after a restart of the server,
with the time limit counted from their first start. If you clear the *Directory* in the
configuration of the `/offlevel` plugin, they end with the restart.

Some commands have their own configuration behind the ⚙ button, for example to
change limits or messages. It is the same mechanism as for the other
[plugins](plugins.md).

Players save their hunting grounds with `/addspot`, and send a character which died back to one of them
with a button in Telegram, see [Farm return](../server-features/farm-return.md).

## Offline store

With `/offtrade`, a player leaves the game while the personal store stays open.
The player opens the store in a safe zone as usual and then types the command. The
character stays where it is and sells until one of these happens:

- everything is sold,
- the owner logs in again, and plays on with the open store,
- the *Maximum duration* is over, 3 days by default.

The zen goes into the inventory of the character, and what wasn't sold stays in its
store. The open stores are saved in a file, so they open again after a restart of
the server.

The character leaves its party. Whoever invites it, wants to trade or duel with it
or whispers to it gets the answer that its owner is offline. The session counts as a
connection of its IP address, like `/offlevel`.

You find the open offline stores on the [Online accounts page](online-accounts.md),
where you can also stop them, and what they sold in the
[trade log](logs-and-monitoring.md#trades-and-sales-between-players). Change
*Maximum duration* and *Directory* of the saved file in the configuration of the
command. On a server in a container, the directory has to be on a volume, otherwise
the file is lost with an update.

## World bosses

Use `/bosses` to see which bosses are alive on your server and how long until
defeated bosses return. The Old MU home page shows the same list for the selected
server. When a timer reaches zero, the page waits for the game to confirm the spawn.
The list folds into a button while you scroll down; click the button to open it.

## Weekly Olympiad

The Old MU home page shows the current title holders in the Hall of Heroes.
Each card shows class artwork, the Hero's name, guild, points, wins and losses.
Unclaimed titles appear with a muted portrait.

On Classic servers, type `/oly` to see your points, wins and losses. Register on
server 0 between 20:00 and 23:00 Tbilisi time (UTC+4). You can keep farming online
on any map while queued, alone or in a party. Dying or changing the map keeps your registration; the match
starts once you are back in the game. Joining an event removes it,
and a message tells you so. Once matched, both players warp to the arena even from
different maps. The other duel requirements, including the entrance fee, still apply.
While all arenas are taken, you stay registered and get the next free one. Typing
`/oly open` again keeps the time you already waited. An unanswered party, trade or duel
request is declined when you are drawn. Close NPC and trade windows, though: the draw
passes you over while one is open, and a message tells you when an opponent waits.
If `/oly open` is refused, the message names the exact reason, such as an event, an
open window or the daily limit.
After a win, loss or draw, you return to the spot where you left for the arena.
A party member leaves the party for the match only: the party keeps the place, the
leader stays the leader, and you are back in it when you return. During the match,
you can't join another party.
If MU Helper was running, it pauses for the match and resumes when you arrive
without a second start fee. If the map or tile is unavailable, you go to a
safe zone and the helper stays off.

| Command | What it does |
|---|---|
| `/oly open` | Join the queue for fights against any class. After at least two minutes, a random opponent is drawn from everyone waiting. |
| `/oly leave` | Cancel registration before pairing. |
| `/oly rank` | Show this week's leaders by class. |
| `/oly heroes` | Show the Heroes who hold the titles this week. |
| `/oly chat message` | Send a Hero announcement on the current server. It appears with the system messages and in the chat window. |
| `/oly shop` | Check your Olympiad Coins and available rewards. |
| `/oly buy chaos` | Buy the reward with key `chaos`. See the shop for other keys. |

The weekly score starts at 100. A win adds 10 points and a
loss subtracts 10. The first player to reach the arena score limit wins.
After three minutes the higher score wins, and a tie changes neither rating.
Leaving a match counts as a loss. A character can play ten matches per day,
including draws. Two accounts can meet once per day. Ordinary duels and PvP
kills never award Olympiad points or coins. Olympiad fights leave weekly and
all-time PvP prestige, kills, deaths, assists and the same-opponent limit unchanged.

The countdown clears effects that normally end on death. During the match,
outside targeted buffs and healing skills are blocked, as are health, complex
and elite healing potions. Finish the match to earn three coins for a win
or one for a loss or draw. Forfeits award no coins. Coins carry over each week.

At **00:00 every Monday in Tbilisi**, the previous week's highest-ranked
player with at least five victories that week in each class family
(`MinimumHeroWins` in the plugin configuration) becomes its Hero for
seven days. Promotions count toward the same family. Ties favor more wins,
then fewer losses, then the lower character ID for a reproducible result.
An empty class has no Hero. A player can win again. The title grants Hero
chat, a 5% experience bonus and the client's Hero name color at normal
reputation. It leaves PK penalties intact. Three orbiting lights mark the
active Hero, with no additional combat bonus.

Each Hero also receives five Boxes of Kundun +4 and a +9 Divine Archangel
weapon for their class with +16 additional damage: a staff for Dark Wizards and Magic Gladiators, a sword for
Dark Knights and a crossbow for Elves. The items arrive
when the Hero next enters a map. If the inventory is full, free some space and
change the map to receive the rest. The boxes are kept, but the weapon is lent
for the title week. It can't be traded, stored, sold or dropped, and the server
removes it when the title ends. Take it off before `/oly open`. It can't be
equipped during an Olympiad match.

In Classic Lorencia, a stone and gold stage replaces the fountain at **(141, 128)**.
The extended client adds a golden glow to each Hero and displays the winners
at **(139, 126)**, **(142, 126)**, **(139, 129)** and **(142, 129)**. Each
display shows the character's name and equipment at 125% scale. Select a
Hero to see their points. Vacant positions stay empty. The server checks
local online outfits every ten seconds and saved outfits every two minutes.
The displays follow `/oly heroes` after a manual declaration or Monday handover.
Older standard clients use the stone model for occupied positions.

### Declare Heroes during the week

On the all-in-one server, start the host and enable the plugin. As an
administrator, open **Control Center → Features → PvP → Weekly Olympiad
(/oly) → Declare Heroes**. Compare the current Heroes with the eligible
leaders from `/oly rank`. Confirm to replace the entire list and announce
the new Heroes on the running local channels. Classes without a leader with five
victories lose their title. If no class has one, the current titles stay in place.

The selection survives a restart. Matches continue to count, coins stay
unchanged and Monday's automatic selection uses the full week's results.
Use `/oly heroes` to check the active titles.

### Set a temporary Hero

Choose **Set Hero** beside **Declare Heroes**, enter the exact character name
and choose **Find &amp; preview**. Offline characters are supported. Check the
class, earned Hero and current manual Hero before confirming.

- **Test Hero** defaults to one hour. It enables the aura, Hero chat, statue
  and website display without EXP bonuses, a weapon or boxes.
- **Real Hero** adds the usual EXP bonus and weekly rewards. The weapon is
  on loan. Boxes already granted stay with the player and count toward the
  weekly limit.
- **Remove manual title** ends that character's appointment early.

An appointment replaces the previous manual display for that class. Earned
Heroes retain their benefits. The display returns to the earned Hero after
one hour, 24 hours or at the weekly reset, whichever selected deadline comes
first. All appointments expire by Monday at 00:00 in the event time zone.
Neither action changes match results or requires a channel restart.

### Server setup

Fresh Classic installations enable **Weekly Olympiad (/oly)**. Apply the
optional configuration update of the same name to existing Classic databases.
Use the plugin settings to adjust the schedule, host server, points, limits,
experience bonus and shop. Keep scoring rules fixed through the season because
standings are calculated from recorded results.

Keep the `Olympiad` directory on persistent storage shared across game channels.
Only the host accepts entries and writes results. Back up the weekly JSON
files separately from the database. The OldMu Compose deployment mounts
the public subdirectory read-only on the website. For other deployments,
point `Site__OlympiadHeroesFile` at `Olympiad/public/heroes-0.json`, replacing
0 with the host server ID. Keep the private match files outside the web root.
The Weekly Heroes tab is available at `/ranking.html#heroes`.

## Legend (/legend)

The Legend status is a cosmetic thank you for donors. It belongs to the account,
ends by itself like the VIP status, and gives no strength, items or experience.
The Hero title of the Olympiad stays separate and can't be bought.

| Command | Purpose |
|---|---|
| `/legend` | Show until when the status lasts, and the commands. |
| `/legend text` | Write to the players of all servers, marked with `[Legend]`. |
| `/legend aura` | Hide or show the aura and the announcement on arrival. It's kept until the server restarts. |
| `/legend fire` | Shoot fireworks, only in a safe zone. |

The game also announces when a Legend enters, and the character has the same
golden aura as a Hero. The color of the name, the Hero chat and the statue stay
with the title. A chat ban applies to the Legend chat, too.

Fresh Classic installations enable **Legend status (/legend)**; the configuration
update **Classic: Legend status with aura and chat** adds it to existing Classic
databases. The plugin settings contain the waiting times of the chat, the
fireworks and the announcement. The status itself is the account attribute **Is
Legend** with an end date. A donation website grants it, see
[Accounts](accounts.md); an administrator can also add the grant in the account
editor.
