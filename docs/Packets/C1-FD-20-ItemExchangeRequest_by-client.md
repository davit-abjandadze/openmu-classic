# C1 FD 20 - ItemExchangeRequest (by client)

## Is sent when

Opening Exchange (empty snapshot) or confirming three inventory slots and a zero-based target index.

## Causes the following actions on the server side

Validate the single-use snapshot and return the current list.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |   25   | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xFD  | Packet header - packet type identifier |
| 3 | 1 |    Byte   | 0x20  | Packet header - sub packet type identifier |
| 4 | 16 | Binary |  | Snapshot |
| 20 | 2 | ShortLittleEndian |  | TargetIndex |
| 22 | 3 | Binary |  | Slots |