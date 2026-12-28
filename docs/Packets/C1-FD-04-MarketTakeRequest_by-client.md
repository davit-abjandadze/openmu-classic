# C1 FD 04 - MarketTakeRequest (by client)

## Is sent when

The player of the open source client takes an own item off sale or collects a payment.

## Causes the following actions on the server side

The item or the payment comes into the inventory and the server sends the result.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |   20   | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xFD  | Packet header - packet type identifier |
| 3 | 1 |    Byte   | 0x04  | Packet header - sub packet type identifier |
| 4 | 16 | Binary |  | ListingId; The identifier of the listing. |