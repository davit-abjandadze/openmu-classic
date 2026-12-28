// <copyright file="MarketWindowPage.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

/// <summary>
/// A page of the global market in the game client.
/// </summary>
/// <param name="Configuration">The configuration of the market, or <c>null</c>, if it's closed.</param>
/// <param name="Number">The number of the page, starting with 0.</param>
/// <param name="Count">The number of pages.</param>
/// <param name="ItemsPerCategory">The numbers of found items by the values of <see cref="MarketItemCategory"/>.</param>
/// <param name="Listings">The items of the page.</param>
public sealed record MarketWindowPage(GlobalMarketConfiguration? Configuration, int Number, int Count, IReadOnlyList<int> ItemsPerCategory, IReadOnlyList<MarketWindowListing> Listings);
