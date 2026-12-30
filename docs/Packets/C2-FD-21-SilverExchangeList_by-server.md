# C2 FD 21 - SilverExchangeList (by server)

## Is sent when

The player requested the offers for silver medals or bought one of them.

## Causes the following actions on the client side

Show the offers and the silver medals of the player. Result 0 ready, 1 completed, 2 rejected, 3 unavailable.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC2  | [Packet type](PacketTypes.md) |
| 1 | 2 |    Short   |      | Packet header - length of the packet |
| 3 | 1 |    Byte   | 0xFD  | Packet header - packet type identifier |
| 4 | 1 |    Byte   | 0x21  | Packet header - sub packet type identifier |
| 5 | 16 | Binary |  | Snapshot |
| 21 | 1 | Byte |  | Result |
| 22 | 4 | IntegerLittleEndian |  | SilverMedals; The silver medals of the player: the ones in the inventory and the credited ones. |
| 26 | 1 | Byte |  | OfferCount |
| 27 | SilverExchangeOffer.Length * OfferCount | Array of SilverExchangeOffer |  | Offers |

### SilverExchangeOffer Structure

An item which is sold for silver medals.

Length: 20 Bytes

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 4 | IntegerLittleEndian |  | SilverMedals; The price in silver medals. |
| 4 | 1 | Byte |  | ItemDataLength |
| 5 | 15 | Binary |  | ItemData |