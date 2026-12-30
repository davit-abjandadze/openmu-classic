# C1 FD 02 - MarketSellRequest (by client)

## Is sent when

The player of the open source client puts an item, or some pieces of a stack, on the global market.

## Causes the following actions on the server side

The item or the pieces leave the inventory and the server sends the result.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |   49   | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xFD  | Packet header - packet type identifier |
| 3 | 1 |    Byte   | 0x02  | Packet header - sub packet type identifier |
| 4 | 16 | Binary |  | ItemId; The identifier of the item, from the list of the items which can be sold. |
| 20 | 8 | Binary |  | ItemVersion; The version of the item, from the list of the items which can be sold. |
| 28 | 2 | ShortLittleEndian |  | Bless; The amount of the currency Jewel of Bless. |
| 30 | 2 | ShortLittleEndian |  | Soul; The amount of the currency Jewel of Soul. |
| 32 | 2 | ShortLittleEndian |  | Life; The amount of the currency Jewel of Life. |
| 34 | 2 | ShortLittleEndian |  | Chaos; The amount of the currency Jewel of Chaos. |
| 36 | 2 | ShortLittleEndian |  | SilverMedal; The amount of the currency Silver Medal. |
| 38 | 2 | ShortLittleEndian |  | Kundun1; The amount of the currency Box of Kundun +1. |
| 40 | 2 | ShortLittleEndian |  | Kundun2; The amount of the currency Box of Kundun +2. |
| 42 | 2 | ShortLittleEndian |  | Kundun3; The amount of the currency Box of Kundun +3. |
| 44 | 2 | ShortLittleEndian |  | Kundun4; The amount of the currency Box of Kundun +4. |
| 46 | 2 | ShortLittleEndian |  | Kundun5; The amount of the currency Box of Kundun +5. |
| 48 | 1 | Byte |  | Pieces; The number of pieces of a stack which are sold. The whole item is sold when it's 0 or missing, as in the messages of older clients. |