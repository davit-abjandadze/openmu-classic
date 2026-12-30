# C1 F1 07 - LoginOrigin (by client)

## Is sent when

Right before a login packet, by clients which log in again by themselves after a lost connection.

## Causes the following actions on the server side

If the player typed the login, it ends the session of the account on another device. A login which the client sends by itself never does.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |   21   | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xF1  | Packet header - packet type identifier |
| 3 | 1 |    Byte   | 0x07  | Packet header - sub packet type identifier |
| 4 | 1 | Boolean |  | IsTypedByPlayer; If true, the player entered the login. If false, the client logs in again by itself. |
| 5 | 16 | Binary |  | ClientId; A random identifier of the running client, which stays the same until it's closed. |