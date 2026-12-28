// <copyright file="MarketOffer.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

/// <summary>
/// An item which is on sale on the global market.
/// </summary>
/// <param name="Listing">The listing, without the content of its storage.</param>
/// <param name="Item">The description of the item.</param>
/// <param name="Price">The price.</param>
public sealed record MarketOffer(MarketListing Listing, MarketItemDescription Item, MarketPrice Price)
{
    /// <summary>
    /// Creates the offer of a listing.
    /// </summary>
    /// <param name="listing">The listing.</param>
    /// <returns>The offer, or <c>null</c>, if the listing can't be read.</returns>
    public static MarketOffer? TryCreate(MarketListing listing)
        => MarketItemDescription.FromJson(listing.ItemDescription) is { } item && MarketPrice.TryParse(listing.Price) is { } price
            ? new MarketOffer(listing, item, price)
            : null;
}
