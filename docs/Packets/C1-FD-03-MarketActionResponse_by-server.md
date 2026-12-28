# C1 FD 03 - MarketActionResponse (by server)

## Is sent when

The player of the open source client sold, bought or took something on the global market.

## Causes the following actions on the client side

The client shows the result.

## Structure

| Index | Length | Data Type | Value | Description |
|-------|--------|-----------|-------|-------------|
| 0 | 1 |   Byte   | 0xC1  | [Packet type](PacketTypes.md) |
| 1 | 1 |    Byte   |   6   | Packet header - length of the packet |
| 2 | 1 |    Byte   | 0xFD  | Packet header - packet type identifier |
| 3 | 1 |    Byte   | 0x03  | Packet header - sub packet type identifier |
| 4 | 1 | MarketAction |  | Action |
| 5 | 1 | MarketResult |  | Result |

### MarketAction Enum

Defines what the player did.

| Value | Name | Description |
|-------|------|-------------|
| 0 | Sell | An item was put on the market. |
| 1 | Buy | An item was bought. |
| 2 | Take | An item was taken off sale or a payment was collected. |

### MarketResult Enum

Defines how it went.

| Value | Name | Description |
|-------|------|-------------|
| 0 | Success | It worked. |
| 1 | Closed | The market is closed. |
| 2 | NotInGame | The player isn't in the game. |
| 3 | Busy | The player does something else, e.g. a trade. |
| 4 | ItemNotAvailable | The item isn't in the inventory anymore, has changed or can't be sold. |
| 5 | InvalidPrice | The price isn't possible. |
| 6 | TooManyListings | The account has no free place on the market. |
| 7 | ListingNotAvailable | The item isn't on sale anymore. |
| 8 | OwnListing | The item belongs to the player. |
| 9 | LackOfCurrency | The player hasn't enough for the price. |
| 10 | ExactAmountNeeded | The player has only bundles which would have to be split. |
| 11 | InventoryFull | There is not enough space in the inventory. What didn't fit waits on the market. |
| 12 | Failed | It didn't work and nothing changed. |