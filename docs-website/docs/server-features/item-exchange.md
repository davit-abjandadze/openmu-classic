---
title: Item exchange
sidebar_label: Item exchange
description: Choose three excellent inventory items and exchange them for a selected reward.
---

Press **Alt + B** or open **Exchange** from the window menu. The window works
independently of Global Market. Select a reward, then open **Inventory** and choose three
excellent items. The number after # identifies the inventory slot, so two
copies of the same item can be distinguished. Click a selected item to
remove it from the selection.

Check the three items under **You give**. Clicking **Exchange** immediately
submits the selection without a second confirmation.
The window then shows the received item with all its options; **OK** or Esc
leads back to the list.
The server checks the original item instances, levels, options, and slots again.
A missing or changed selection cancels the exchange. If the reward does not
fit, the three items stay in their original slots. **Refresh** retrieves a
new inventory view and clears the selection.

## Which items can be given in

An item of a lower group takes excellent items of its drop level or higher.
Items of the **Boxes of Kundun +3, +4 and +5** form three groups above them.
Their drop levels overlap, so these groups go by lists of items instead:

- An item of a box group takes only items of the same or a higher box group.
  Dark Phoenix (+4) never gives Great Dragon (+5).
- A weapon of a box group takes only weapons. Armor takes weapons, too.
- Shields count as armor. The Elemental Shield can be obtained, but doesn't
  count as an item of a box group when it's given in; the Dragon Shield can't
  be obtained and doesn't count, either.

## Chat command

`/exchange dragon armor` shows which items would be given in, and
`/exchange dragon armor yes` exchanges them. It follows the same rules and
takes the lowest suitable items first. Clients without the window use it.

## Server settings

Enable the existing **Chat command: /exchange** plugin and set the required
count to three. The window reads active reward definitions, drop-level ranges
and option chances from that configuration. Equipped items and personal
store slots cannot be used. Exchanges are unavailable during trade or crafting.

A tier with a **Box of Kundun level** is one of the box groups: its target
items are also the list of the items which it takes, except the ones under
**Items not taken**. Its drop levels don't matter.

Use matching client and server builds with the FD 20 request and response.
