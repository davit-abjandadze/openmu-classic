# C2 FD 02 - MarketSellableItems (by server)

## Is sent when

The player of the open source client requested the own sales, or something changed about them.

## Causes the following actions on the client side

The client shows the items which can be sold.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC2  | [Packet type](PacketTypes.md) |
| 1 | 2 |    Short   |      | Packet header - length of the packet |
| 3 | 1 |    Byte   | 0xFD  | Packet header - packet type identifier |
| 4 | 1 |    Byte   | 0x02  | Packet header - sub packet type identifier |
| 5 | 1 | Byte |  | ItemCount |
| 6 | MarketSellableItem.Length * ItemCount | Array of MarketSellableItem |  | Items |

### MarketSellableItem Structure

An item of the inventory which can be sold.

Length: 25 Bytes

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 | Byte |  | Slot; The slot of the item in the inventory. |
| 1 | 16 | Binary |  | Id; The identifier of the item. |
| 17 | 8 | Binary |  | Version; The version of the item. It changes with the item. |