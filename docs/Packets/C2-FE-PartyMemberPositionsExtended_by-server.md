# C2 FE - PartyMemberPositionsExtended (by server)

## Is sent when

A member of the party moved, changed the map, came or left.

## Causes the following actions on the client side

The open source client shows where the party members are on its full-screen map (Tab) and in the party window. Replaces all previously sent positions. The original client ignores this packet.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC2  | [Packet type](PacketTypes.md) |
| 1 | 2 |    Short   |      | Packet header - length of the packet |
| 3 | 1 |    Byte   | 0xFE  | Packet header - packet type identifier |
| 4 | 1 | Byte |  | Count |
| 5 | PartyMemberPosition.Length * Count | Array of PartyMemberPosition |  | Members |

### PartyMemberPosition Structure

The position of a party member, including the player itself. Members who aren't in the game or whose position is a secret are missing.

Length: 13 Bytes

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 10 | String |  | Name |
| 10 | 1 | Byte |  | MapNumber |
| 11 | 1 | Byte |  | PositionX |
| 12 | 1 | Byte |  | PositionY |