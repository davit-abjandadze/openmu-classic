# C3 22 FE - InventoryMoneyUpdateExtended (by server)

## Is sent when

The players money amount of the inventory has been changed and needs an update.

## Causes the following actions on the client side

The money is updated in the inventory user interface of the open source client.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC3  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |   16   | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0x22  | Packet header - packet type identifier |
| 3 | 1 |    Byte   | 0xFE  | Packet header - sub packet type identifier |
| 4 | 4 | IntegerBigEndian |  | Money; The money as in InventoryMoneyUpdate, but never more than 2147483647, for clients which don't know TotalMoney. |
| 8 | 8 | LongLittleEndian |  | TotalMoney; The money, which can be more than 2147483647. It's appended after the 8 bytes of InventoryMoneyUpdate, so a client can tell by the packet length whether it was sent. |