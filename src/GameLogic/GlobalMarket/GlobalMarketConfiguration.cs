// <copyright file="GlobalMarketConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

/// <summary>
/// The configuration of the <see cref="GlobalMarketPlugIn"/>.
/// </summary>
public class GlobalMarketConfiguration
{
    /// <summary>
    /// Gets or sets the maximum number of listings of an account. Sold items count until their payment is delivered.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.GlobalMarketConfiguration_MaximumListings_Name), Description = nameof(PlugInResources.GlobalMarketConfiguration_MaximumListings_Description))]
    public int MaximumListings { get; set; } = 10;

    /// <summary>
    /// Gets or sets the maximum amount of each currency of a price.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.GlobalMarketConfiguration_MaximumAmount_Name), Description = nameof(PlugInResources.GlobalMarketConfiguration_MaximumAmount_Description))]
    public int MaximumAmount { get; set; } = 255;

    /// <summary>
    /// Gets or sets the interval in which the payments of sold items are delivered to the sellers who are in the game.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.GlobalMarketConfiguration_DeliveryInterval_Name), Description = nameof(PlugInResources.GlobalMarketConfiguration_DeliveryInterval_Description))]
    public TimeSpan DeliveryInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets the maximum time for which an item is on sale. After that, it goes back to its seller. There is no limit, if it's zero.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.GlobalMarketConfiguration_ListingDuration_Name), Description = nameof(PlugInResources.GlobalMarketConfiguration_ListingDuration_Description))]
    public TimeSpan ListingDuration { get; set; } = TimeSpan.FromDays(1);

    /// <summary>
    /// Determines whether an item wasn't sold in time, so that nobody can buy it anymore.
    /// </summary>
    /// <param name="listing">The listing.</param>
    /// <returns><c>true</c>, if the item goes back to its seller.</returns>
    public bool IsExpired(MarketListing listing)
        => listing.State == MarketListingState.OnSale
            && this.ListingDuration > TimeSpan.Zero
            && DateTime.UtcNow - listing.CreatedAt >= this.ListingDuration;
}
