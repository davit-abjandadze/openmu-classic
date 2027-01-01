---
title: Farm return
sidebar_label: Farm return
sidebar_position: 8
description: Players send a character which died back to its hunting ground with a button in Telegram, or it goes back by itself.
---

# Return to the hunting ground

A character which dies wakes up in the town, and stands there until its player comes back. With this
plugin, the [Telegram message](telegram.md) about the death has a button for each hunting ground of the
character. A press sends the character there, and its MU Helper starts again. It works in both cases:

* The game client is running: the client walks the character to the place, and the MU Helper starts there.
* The character hunted with `/offlevel` or its player closed the game: it enters the game without a client
  and goes on hunting. The time of `/offlevel` doesn't start again; the character gets what was left
  of it at its death.

The way is the same as when a player follows a member of the party: on foot, if the place can be reached from where
the character is. Otherwise, it's warped to the map like with the move window, and walks from there. The message about
the return comes when the character is at the place and hunts. If it dies on the way, its player gets the message about
the death with the buttons again; if its player moves it, or something blocks the way, they are told that, too. A game
client which is too old to walk by itself is put to the place after 15 seconds.

## Hunting grounds

The place at which the character hunted last with its MU Helper is remembered by itself. Players save
more places with a command in the game, up to 5 per character:

| Command | Effect |
|---|---|
| `/spot` | Lists the saved places. |
| `/addspot` | Saves the place where the character stands, with the name of the map. |
| `/addspot Hydra left` | The same with an own name. |
| `/spot del 2` | Deletes the second place of the list. |
| `/spot auto` | Turns the automatic return on or off. |

A place must be on a map of the move window, outside of the town, and not too close to a boss.

## Rules

The game server decides whether a return is possible, and tells the reason when it isn't:

* For a warp, the character pays the zen of the move window and needs its level, also the requirements of the map.
  A way on foot is free.
* A murderer can't return, and neither can a character in an event, a duel or an open window.
* The account must not be in use by another character of it.
* A character which was killed by another player leaves after 60 seconds, others at once.
* A character which hunts already is only moved after a second question.

## Automatic return

A player can let a character go back to its last place by itself, 10 seconds after a death, up to 3 times
per hour. When the player is there and moves the character or starts the MU Helper, it stays. When the player closes the
game before that, the character stays out of the game.

## Free returns and the attribute

An account has 3 free returns. After them, and for the automatic return, it needs the attribute
**Farm Return**, which is granted to the account without an end. A website can sell it: `POST /api/donations/farm-return`
(see [Accounts](../admin-panel/accounts.md)) gives it to an account.

You change the numbers above in the configuration of the plugin *Return to the hunting ground*. To make it free for everyone,
set *Free returns* to a high number; the automatic return still needs the attribute then. With *Hint about Telegram*, a player whose account
isn't linked to Telegram is told about it once a day after a death.

The places are saved in a file (`farm-return.json`) in the *Directory* of the configuration. On a server in a container,
the directory has to be on a volume, otherwise the file is lost with an update.
