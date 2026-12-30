# C1 BE - JewelStackSplitRequest (by client)

## Is sent when

The player of the open source client makes a right click on a stack of jewels in the inventory.

## Causes the following actions on the server side

One jewel is taken off the stack and put into a free slot of the inventory.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |   4   | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xBE  | Packet header - packet type identifier |
| 3 | 1 | Byte |  | ItemSlot; The slot of the stack in the inventory. |