---
title: Telegram
sidebar_label: Telegram
sidebar_position: 6
description: A Telegram bot which tells players what happens to their characters while they are away.
---

# Telegram messages to players

A Telegram bot can tell players what happens to their own characters while they are away:

* A character died: with the map, the killer, and whether its offline leveling ended with that.
* The server was restarted: the character is back and goes on hunting, it's back but its MU Helper
  is off, or it isn't back after 5 minutes.
* The offline leveling ended, because its time or the zen of the character was used up.

A message about a character which stands still now has a button for each of its hunting grounds, with which its
player sends it back: see [Farm return](farm-return.md).

Deaths in events, duels and the castle siege are left out, and there's at most one message about a
death per character in 5 minutes. The plugin *Messages about the own character* finds out about both, and has
settings for the times. It saves every few seconds which characters are in the game, so the messages
about a restart come from the second restart on after the plugin was installed.

The same messages are available as [direct messages in Discord](discord.md#direct-messages).

## Setting it up

1. Open the chat with [@BotFather](https://t.me/BotFather) in Telegram, send `/newbot` and answer the
   questions about its name. You get a token. Use a bot of its own: Telegram gives the messages of the players to one
   program only, so another program must not read them with the same token.
2. Set the token and the public address of your website, on which players link their account:

   | Setting | Environment variable |
   |---|---|
   | `PlayerTelegram:BotToken` | `PlayerTelegram__BotToken` |
   | `PlayerTelegram:SiteUrl` | `PlayerTelegram__SiteUrl` |

3. Restart the server. The log says `The Telegram bot for players is connected`.

Without a token there is no bot, and everything else works as before. The token is a secret: whoever
has it can write to your players in the name of the bot.

## How players turn it on

Players sign in on the website of the server, which asks the API for a link to the bot
(`POST /api/accounts/{account}/own/telegram-link`). They open it and press *Start*. The link contains
a code which works once and for 10 minutes. Several accounts can be linked to one chat.

The bot understands these messages:

| Message | Effect |
|---|---|
| `/start <code>` | Links the account and turns on both kinds of messages |
| `/farm` | Shows where the characters are, with the buttons to send them back to hunt |
| `/status` | Shows what is turned on |
| `/death` | Turns the messages about deaths on or off |
| `/restart` | Turns the messages after a restart on or off |
| `/stop` | Unlinks all accounts of the chat |

The language of the website becomes the language of the messages: English, Russian or Georgian. A linked
chat receives messages and can send the characters of its accounts back to their hunting grounds. Unlike a linked
Discord user, it can't change the password or anything else of the account.
