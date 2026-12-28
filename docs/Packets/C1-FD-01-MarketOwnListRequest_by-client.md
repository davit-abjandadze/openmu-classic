# C1 FD 01 - MarketOwnListRequest (by client)

## Is sent when

The player of the open source client looks at the own sales in the window of the global market, or wants to sell an item.

## Causes the following actions on the server side

The server sends the own listings and the items of the inventory which can be sold.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |   4   | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xFD  | Packet header - packet type identifier |
| 3 | 1 |    Byte   | 0x01  | Packet header - sub packet type identifier |