// <copyright file="MarketActionResult.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// The result of an action of a player on the <see cref="IGlobalMarket"/>.
/// </summary>
public enum MarketActionResult
{
    /// <summary>
    /// The action was successful.
    /// </summary>
    Success,

    /// <summary>
    /// The market is closed.
    /// </summary>
    Closed,

    /// <summary>
    /// The account isn't in the game with a character, so there is no inventory.
    /// </summary>
    NotInGame,

    /// <summary>
    /// The character is in the game, but does something else, e.g. a trade.
    /// </summary>
    Busy,

    /// <summary>
    /// The item isn't in the inventory anymore, changed in the meantime, or can't be sold.
    /// </summary>
    ItemNotAvailable,

    /// <summary>
    /// The price contains an unknown currency or an amount which isn't allowed.
    /// </summary>
    InvalidPrice,

    /// <summary>
    /// The account has the maximum number of listings already.
    /// </summary>
    TooManyListings,

    /// <summary>
    /// The listing doesn't exist anymore, e.g. because someone else bought the item.
    /// </summary>
    ListingNotAvailable,

    /// <summary>
    /// The item belongs to the own account.
    /// </summary>
    OwnListing,

    /// <summary>
    /// The inventory doesn't contain the price.
    /// </summary>
    LackOfCurrency,

    /// <summary>
    /// The inventory contains the price, but only in bundles which would have to be split.
    /// </summary>
    ExactAmountNeeded,

    /// <summary>
    /// The inventory has no space for all of the items. The ones which don't fit stay on the market.
    /// </summary>
    InventoryFull,

    /// <summary>
    /// An error occurred, and nothing changed.
    /// </summary>
    Failed,
}
