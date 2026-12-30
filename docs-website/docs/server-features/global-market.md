---
title: Global market
sidebar_label: Global market
sidebar_position: 7
description: Players sell and buy items on the website, without meeting each other in the game.
---

On the global market, players sell items for jewels, silver medals and boxes on
the website. The seller doesn't have to stay in the game: the item waits on the
market until somebody buys it, but not longer than one day.

The plugin **Global market** is deactivated by default. Activate it on the
[Plugins](../admin-panel/plugins.md) page; this works without a restart.

## Selling and buying

Players sign in on the website with their game account and use the market with
the character which is in the game at that moment. The game server itself moves
the items, so what they do on the website is visible in the game immediately.

* **Selling** takes the item out of the inventory. Items which can't be traded
  or sold in a personal store can't be sold here, too, and neither can items
  which are bound to a character or lent, like the weapon of an Olympiad hero.
  Healing and mana potions (and apples) aren't offered for selling either.
* **Of a stack**, e.g. five Silver Medals, also only some pieces can be sold. The
  price is for all of these pieces together.
* **Buying** takes the price out of the inventory and puts the item into it. The
  buyer needs exactly the pieces of the price and space for the item. Bundles of
  jewels aren't split.
* **Taking an item off sale** puts it back into the inventory.
* **An item which isn't sold within a day** can't be bought anymore. It goes back
  into the inventory of the seller, at the latest 30 seconds after the seller is
  in the game. When there is not enough space, it waits on the market.
* **The payment** is delivered to the inventory of the seller, at the latest 30
  seconds after the seller is in the game. When there is not enough space, the
  rest waits on the market.

Nothing of this is possible while the character is busy, e.g. with a trade, an
open vault, a personal store or an Olympiad match.

The prices can be paid with these items: Jewel of Bless, Soul, Life and Chaos,
the Silver Medal and the Boxes of Kundun +1 to +5.

The list can be filtered by class, item type, level, currency and options. An item
is shown when it has all chosen options.

## Settings

| Setting | Default | Meaning |
|---|---|---|
| Maximum listings | 10 | The maximum number of items which an account can have on the market. A sold item counts until its payment is delivered. |
| Maximum amount | 255 | The maximum amount of each currency of a price. |
| Delivery interval | 30 seconds | How often the payments, and the items which weren't sold in time, are delivered to the sellers who are in the game. |
| Listing duration | 1 day | The maximum time for which an item is on sale. There is no limit when it's zero. |

## Closing the market

Deactivate the plugin to close the market, e.g. when there is a problem. Then
nobody can sell or buy anything, but the players still get their items and
payments back on the website. Nothing is lost.

## When a player complains

Every sale is one line with `[Market]` in the
[trade log](../admin-panel/logs-and-monitoring.md#trades-and-sales-between-players),
with the item, the price, the buyer and the seller. The items on the market and
the payments which wait for their seller are in the table `data."MarketListing"`
of the database.

An item is always in exactly one place, in an inventory or on the market. When
the database connection breaks in the middle of a sale, so that the game server
can't know the result, it disconnects the player instead of guessing. After the
next login, the inventory is the one of the database.
