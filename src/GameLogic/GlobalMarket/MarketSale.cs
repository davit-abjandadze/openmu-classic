// <copyright file="MarketSale.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

/// <summary>
/// A finished sale on the global market.
/// </summary>
/// <param name="Buyer">The buyer.</param>
/// <param name="Item">The item, which is in the inventory of the buyer now.</param>
/// <param name="Listing">The listing.</param>
/// <param name="Price">The price.</param>
public sealed record MarketSale(Player Buyer, Item Item, MarketListing Listing, MarketPrice Price);
