// <copyright file="IGlobalMarketViewPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Views.GlobalMarket;

using MUnique.OpenMU.GameLogic.GlobalMarket;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Interface of a view whose implementation shows the global market in the game client.
/// </summary>
public interface IGlobalMarketViewPlugIn : IViewPlugIn
{
    /// <summary>
    /// Shows a page of the items on sale.
    /// </summary>
    /// <param name="page">The page.</param>
    ValueTask ShowPageAsync(MarketWindowPage page);

    /// <summary>
    /// Shows the own listings.
    /// </summary>
    /// <param name="listings">The listings.</param>
    ValueTask ShowOwnListingsAsync(IReadOnlyList<MarketWindowListing> listings);

    /// <summary>
    /// Shows the items of the inventory which can be sold.
    /// </summary>
    /// <param name="items">The items.</param>
    ValueTask ShowSellableItemsAsync(IReadOnlyList<MarketTraderItem> items);

    /// <summary>
    /// Shows the result of an action.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="result">The result.</param>
    ValueTask ShowResultAsync(MarketAction action, MarketActionResult result);
}
