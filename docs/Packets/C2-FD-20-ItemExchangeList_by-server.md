# C2 FD 20 - ItemExchangeList (by server)

## Is sent when

The player requested an exchange list or confirmed an exchange.

## Causes the following actions on the client side

Show available targets and inventory. Result 0 ready, 1 completed, 2 rejected, 3 unavailable.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC2  | [Packet type](PacketTypes.md) |
| 1 | 2 |    Short   |      | Packet header - length of the packet |
| 3 | 1 |    Byte   | 0xFD  | Packet header - packet type identifier |
| 4 | 1 |    Byte   | 0x20  | Packet header - sub packet type identifier |
| 5 | 16 | Binary |  | Snapshot |
| 21 | 1 | Byte |  | Result |
| 22 | 1 | Byte |  | TwoOptions |
| 23 | 1 | Byte |  | ThreeOptions |
| 24 | 1 | Byte |  | Luck |
| 25 | 1 | Byte |  | MaxOption |
| 26 | 2 | ShortLittleEndian |  | EntryCount |
| 28 | 1 | Byte |  | ReceivedSlot; The inventory slot of the received item after a completed exchange, otherwise 0. |
| 29 | ExchangeEntry.Length * EntryCount | Array of ExchangeEntry |  | Entries |

### ExchangeEntry Structure

A target (slot zero) or an excellent inventory item. A target with a box level takes only items of this box level or higher, and a weapon of it takes only weapons; the drop levels count for the other targets.

Length: 22 Bytes

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 | Byte |  | Slot |
| 1 | 1 | Byte |  | MinimumDropLevel |
| 2 | 1 | Byte |  | MaximumDropLevel |
| 3 | 1 | Byte |  | DropLevel |
| 4 | 1 | Byte |  | BoxOfKundunLevel |
| 5 | 1 | Boolean |  | IsWeapon |
| 6 | 1 | Byte |  | ItemDataLength |
| 7 | 15 | Binary |  | ItemData |