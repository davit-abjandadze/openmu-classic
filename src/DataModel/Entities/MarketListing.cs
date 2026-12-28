// <copyright file="MarketListing.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.DataModel.Entities;

/// <summary>
/// An item which an account sells on the global market.
/// </summary>
/// <remarks>
/// The item leaves the inventory of the seller when it's put on the market, so it can be bought while the seller isn't
/// in the game. It waits in the <see cref="Storage"/>, and so does the payment after the sale. A listing without
/// anything in its storage doesn't exist: it's deleted together with the storage.
/// It's not part of the <see cref="Account"/> aggregate, because others buy the item while a game server may hold
/// the account of the seller in memory. That's why it refers to its account by identifier.
/// </remarks>
[AggregateRoot]
public class MarketListing
{
    /// <summary>
    /// Gets or sets the identifier.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the account of the seller.
    /// </summary>
    public Guid AccountId { get; set; }

    /// <summary>
    /// Gets or sets the name of the character which put the item on the market.
    /// </summary>
    public string SellerName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the price, as the text of the amounts of each currency. It never changes.
    /// </summary>
    public string Price { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the description of the item as JSON, for showing the market without loading all of its items.
    /// It never gets outdated, because nobody can change an item which is on the market.
    /// </summary>
    public string ItemDescription { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public MarketListingState State { get; set; }

    /// <summary>
    /// Gets or sets the timestamp at which the item was put on the market.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets the timestamp at which the item was sold; <c>null</c>, if it's still on sale.
    /// </summary>
    public DateTime? SoldAt { get; set; }

    /// <summary>
    /// Gets or sets the name of the character which bought the item; <c>null</c>, if it's still on sale.
    /// </summary>
    public string? BuyerName { get; set; }

    /// <summary>
    /// Gets or sets the storage with the item on sale, or with the payment after the sale.
    /// </summary>
    [MemberOfAggregate]
    public virtual ItemStorage? Storage { get; set; }
}
