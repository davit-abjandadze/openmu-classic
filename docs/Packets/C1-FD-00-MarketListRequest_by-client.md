# C1 FD 00 - MarketListRequest (by client)

## Is sent when

The player of the open source client opened the window of the global market, turned a page of it or changed the filter.

## Causes the following actions on the server side

The server sends the requested page of the items on sale.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |   49   | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xFD  | Packet header - packet type identifier |
| 3 | 1 |    Byte   | 0x00  | Packet header - sub packet type identifier |
| 4 | 2 | ShortLittleEndian |  | Page; The number of the page, starting with 0. |
| 6 | 1 | Byte |  | Category; 0 = all, 1 = weapons, 2 = shields, 3 = armor, 4 = wings, 5 = other items. |
| 7 | 1 | Byte |  | CharacterClass; The class which can use the item: 0 = all, 1 = Dark Wizard, 2 = Dark Knight, 3 = Fairy Elf, 4 = Magic Gladiator. |
| 8 | 1 | Byte |  | Currency; The currency which the price contains: 0 = all, otherwise the position of the currency in the price, starting with 1. |
| 9 | 1 | Byte |  | MinimumLevel; The minimum level of the item. |
| 10 | 1 | Byte |  | MinimumOptionLevel; The minimum level of the usual option of the item, e.g. 4 for +16 damage. |
| 11 | 1 | Byte |  | SortOrder; 0 = newest, 1 = highest level, 2 = lowest price, 3 = highest price, 4 = lowest level. The price orders need a currency. |
| 12 | 4 | IntegerLittleEndian |  | Options; The options which the item must have, one bit for each. |
| 16 | 32 | String |  | SearchText; A part of the name of the item or of its seller. |
| 48 | 1 | Byte |  | PageSize; The number of items on a page. |