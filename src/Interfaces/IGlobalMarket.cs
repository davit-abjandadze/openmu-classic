// <copyright file="IGlobalMarket.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// The market on which the players sell and buy items, without meeting each other.
/// It's implemented by the game servers, because the items come from the inventories of players who are in the game.
/// </summary>
public interface IGlobalMarket
{
    /// <summary>
    /// Gets the settings; or <c>null</c>, if the market is closed.
    /// </summary>
    MarketSettings? Settings { get; }

    /// <summary>
    /// Gets the character with which an account is in the game.
    /// </summary>
    /// <param name="loginName">The login name of the account.</param>
    /// <returns>The character; or <c>null</c>, if the account isn't in the game with a character.</returns>
    ValueTask<MarketTrader?> GetTraderAsync(string loginName);

    /// <summary>
    /// Puts an item of the inventory, or some pieces of a stack, on the market.
    /// </summary>
    /// <param name="loginName">The login name of the account.</param>
    /// <param name="itemId">The identifier of the item.</param>
    /// <param name="itemVersion">The <see cref="MarketTraderItem.Version"/> which was shown to the player.</param>
    /// <param name="price">The amounts by the keys of the currencies, for all pieces together.</param>
    /// <param name="pieces">The number of pieces of a stack which are sold; or <c>null</c>, to sell the whole item.</param>
    /// <returns>The result.</returns>
    ValueTask<MarketActionResult> SellAsync(string loginName, Guid itemId, string itemVersion, IReadOnlyDictionary<string, int> price, int? pieces);

    /// <summary>
    /// Buys an item. It gets into the inventory, and the price leaves it.
    /// </summary>
    /// <param name="loginName">The login name of the account.</param>
    /// <param name="listingId">The identifier of the listing.</param>
    /// <returns>The result.</returns>
    ValueTask<MarketActionResult> BuyAsync(string loginName, Guid listingId);

    /// <summary>
    /// Takes the content of an own listing into the inventory: the item, if it's still on sale, or the payment.
    /// </summary>
    /// <param name="loginName">The login name of the account.</param>
    /// <param name="listingId">The identifier of the listing.</param>
    /// <returns>The result.</returns>
    ValueTask<MarketActionResult> TakeAsync(string loginName, Guid listingId);
}
