# C1 FD 21 - SilverExchangeRequest (by client)

## Is sent when

Opening the silver medal page of the Exchange window (empty snapshot) or buying one of its offers.

## Causes the following actions on the server side

The offer is paid with silver medals, if the snapshot is still valid, and the current offers are returned.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |   21   | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xFD  | Packet header - packet type identifier |
| 3 | 1 |    Byte   | 0x21  | Packet header - sub packet type identifier |
| 4 | 16 | Binary |  | Snapshot |
| 20 | 1 | Byte |  | OfferIndex; The zero-based index of the offer in the last SilverExchangeList. |