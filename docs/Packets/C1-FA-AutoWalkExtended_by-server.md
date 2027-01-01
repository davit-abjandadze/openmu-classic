# C1 FA - AutoWalkExtended (by server)

## Is sent when

The character of the player goes back to its hunting ground, e.g. because of a button in Telegram, and is on the right map already.

## Causes the following actions on the client side

The open source client lets the character walk there by itself, like after a click on the full-screen map (Tab). It ends when the player moves the character. The original client ignores this packet.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |   6   | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xFA  | Packet header - packet type identifier |
| 3 | 1 | Byte |  | MapNumber; The map of the place. On another one, the character stays where it is. |
| 4 | 1 | Byte |  | PositionX |
| 5 | 1 | Byte |  | PositionY |