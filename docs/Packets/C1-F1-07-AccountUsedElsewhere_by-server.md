# C1 F1 07 - AccountUsedElsewhere (by server)

## Is sent when

The account is played on another device. It's only sent to clients which sent a LoginOrigin packet.

## Causes the following actions on the client side

The client tells the player why the session ended (a LogoutResponse follows), or why its automatic login was refused (instead of a LoginResponse), and doesn't log in again by itself.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |   5   | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xF1  | Packet header - packet type identifier |
| 3 | 1 |    Byte   | 0x07  | Packet header - sub packet type identifier |
| 4 | 1 | Boolean |  | IsLoginRefused; If true, an automatic login was refused. If false, the session of this client ends, because the player logged in on another device. |