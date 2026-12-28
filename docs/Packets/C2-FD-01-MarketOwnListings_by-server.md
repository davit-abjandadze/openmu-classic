# C2 FD 01 - MarketOwnListings (by server)

## Is sent when

The player of the open source client requested the own sales, or something changed about them.

## Causes the following actions on the client side

The client shows the own sales.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC2  | [Packet type](PacketTypes.md) |
| 1 | 2 |    Short   |      | Packet header - length of the packet |
| 3 | 1 |    Byte   | 0xFD  | Packet header - packet type identifier |
| 4 | 1 |    Byte   | 0x01  | Packet header - sub packet type identifier |
| 5 | 1 | Byte |  | ListingCount |
| 6 | MarketListing.Length * ListingCount | Array of MarketListing |  | Listings |

### MarketListing Structure

An item on the global market.

Length: 63 Bytes

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 16 | Binary |  | Id; The identifier of the listing. |
| 16 | 1 | Byte |  | State; 0 = on sale by somebody else, 1 = on sale by the player, 2 = sold by the player, the payment waits. |
| 17 | 2 | ShortLittleEndian |  | Bless; The amount of the currency Jewel of Bless. |
| 19 | 2 | ShortLittleEndian |  | Soul; The amount of the currency Jewel of Soul. |
| 21 | 2 | ShortLittleEndian |  | Life; The amount of the currency Jewel of Life. |
| 23 | 2 | ShortLittleEndian |  | Chaos; The amount of the currency Jewel of Chaos. |
| 25 | 2 | ShortLittleEndian |  | SilverMedal; The amount of the currency Silver Medal. |
| 27 | 2 | ShortLittleEndian |  | Kundun1; The amount of the currency Box of Kundun +1. |
| 29 | 2 | ShortLittleEndian |  | Kundun2; The amount of the currency Box of Kundun +2. |
| 31 | 2 | ShortLittleEndian |  | Kundun3; The amount of the currency Box of Kundun +3. |
| 33 | 2 | ShortLittleEndian |  | Kundun4; The amount of the currency Box of Kundun +4. |
| 35 | 2 | ShortLittleEndian |  | Kundun5; The amount of the currency Box of Kundun +5. |
| 37 | 10 | String |  | CharacterName; The name of the seller; when it's sold, the one of the buyer. |
| 47 | 1 | Byte |  | ItemDataLength; The length of the used part of the item data. |
| 48 | 15 | Binary |  | ItemData; The item, serialized as in the inventory messages of the open source client. A sold item has no options, because the buyer has it. |