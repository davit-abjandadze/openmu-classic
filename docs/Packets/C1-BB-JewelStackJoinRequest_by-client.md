# C1 BB - JewelStackJoinRequest (by client)

## Is sent when

The player of the open source client clicks the button which joins the jewels in the inventory.

## Causes the following actions on the server side

The jewels of the same kind in the inventory are joined to as few stacks as possible.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |   3   | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xBB  | Packet header - packet type identifier |