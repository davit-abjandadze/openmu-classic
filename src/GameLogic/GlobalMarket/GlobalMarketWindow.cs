// <copyright file="GlobalMarketWindow.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Views.GlobalMarket;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;

/// <summary>
/// The window of the global market in the game client. The items are moved by the <see cref="GlobalMarketActions"/>, like
/// for the website.
/// </summary>
public static class GlobalMarketWindow
{
    private const int MaximumPageSize = 20;

    /// <summary>
    /// Shows a page of the items on sale.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="filter">What the player looks for.</param>
    /// <param name="pageNumber">The number of the page, starting with 0. After the last page, it's the last one.</param>
    /// <param name="pageSize">The number of items on a page.</param>
    public static async ValueTask ShowPageAsync(Player player, MarketFilter filter, int pageNumber, int pageSize)
    {
        if (player.Account is not { } account || player.SelectedCharacter is null)
        {
            return;
        }

        var page = GlobalMarketPlugIn.GetActive(player.GameContext) is { } market
            ? await CreatePageAsync(player.GameContext, market, account.GetId(), filter, pageNumber, Math.Clamp(pageSize, 1, MaximumPageSize)).ConfigureAwait(false)
            : new MarketWindowPage(null, 0, 0, new int[Enum.GetValues<MarketItemCategory>().Length], []);
        await player.InvokeViewPlugInAsync<IGlobalMarketViewPlugIn>(p => p.ShowPageAsync(page)).ConfigureAwait(false);
    }

    /// <summary>
    /// Shows the own listings and the items which can be sold.
    /// </summary>
    /// <param name="player">The player.</param>
    public static async ValueTask ShowOwnAsync(Player player)
    {
        if (player.Account is not { } account || player.SelectedCharacter is null)
        {
            return;
        }

        // The own items can be taken back while the market is closed, too.
        var offers = GlobalMarketPlugIn.GetActive(player.GameContext)?.Offers ?? new MarketOfferCache();
        IReadOnlyList<MarketListing> listings;
        using (var context = player.GameContext.PersistenceContextProvider.CreateNewPlayerContext(player.GameContext.Configuration))
        {
            listings = await context.GetMarketListingsOfAccountsAsync([account.GetId()], null).ConfigureAwait(false);
        }

        var ownListings = new List<MarketWindowListing>();
        foreach (var offer in listings.Select(MarketOffer.TryCreate).OfType<MarketOffer>())
        {
            var isSold = offer.Listing.State == MarketListingState.Sold;
            var item = isSold
                ? CreateSoldItem(player.GameContext, offer.Item)
                : await offers.GetItemAsync(player.GameContext, offer.Listing.GetId()).ConfigureAwait(false);
            if (item is not null)
            {
                ownListings.Add(new MarketWindowListing(offer.Listing.GetId(), true, isSold, (isSold ? offer.Listing.BuyerName : offer.Listing.SellerName) ?? string.Empty, offer.Price, item));
            }
        }

        var items = await GlobalMarketActions.GetSellableItemsAsync(player).ConfigureAwait(false);
        await player.InvokeViewPlugInAsync<IGlobalMarketViewPlugIn>(p => p.ShowOwnListingsAsync(ownListings)).ConfigureAwait(false);
        await player.InvokeViewPlugInAsync<IGlobalMarketViewPlugIn>(p => p.ShowSellableItemsAsync(items)).ConfigureAwait(false);
    }

    /// <summary>
    /// Puts an item of the inventory on the market and shows the result.
    /// </summary>
    /// <param name="player">The seller.</param>
    /// <param name="itemId">The identifier of the item.</param>
    /// <param name="itemVersion">The version of the item which was shown to the player.</param>
    /// <param name="price">The amounts by the keys of the currencies, for all pieces together.</param>
    /// <param name="pieces">The number of pieces of a stack which are sold; or <c>null</c>, to sell the whole item.</param>
    public static async ValueTask SellAsync(Player player, Guid itemId, string itemVersion, IReadOnlyDictionary<string, int> price, int? pieces = null)
        => await ShowResultAsync(player, MarketAction.Sell, await GlobalMarketActions.SellAsync(player, itemId, itemVersion, price, pieces).ConfigureAwait(false)).ConfigureAwait(false);

    /// <summary>
    /// Buys an item and shows the result.
    /// </summary>
    /// <param name="player">The buyer.</param>
    /// <param name="listingId">The identifier of the listing.</param>
    public static async ValueTask BuyAsync(Player player, Guid listingId)
        => await ShowResultAsync(player, MarketAction.Buy, await GlobalMarketActions.BuyAsync(player, listingId).ConfigureAwait(false)).ConfigureAwait(false);

    /// <summary>
    /// Takes an own item off sale or collects a payment and shows the result.
    /// </summary>
    /// <param name="player">The seller.</param>
    /// <param name="listingId">The identifier of the listing.</param>
    public static async ValueTask TakeAsync(Player player, Guid listingId)
        => await ShowResultAsync(player, MarketAction.Take, await GlobalMarketActions.TakeAsync(player, listingId).ConfigureAwait(false)).ConfigureAwait(false);

    private static async ValueTask ShowResultAsync(Player player, MarketAction action, MarketActionResult result)
    {
        await player.InvokeViewPlugInAsync<IGlobalMarketViewPlugIn>(p => p.ShowResultAsync(action, result)).ConfigureAwait(false);
        await ShowOwnAsync(player).ConfigureAwait(false);
    }

    private static async ValueTask<MarketWindowPage> CreatePageAsync(IGameContext gameContext, GlobalMarketPlugIn market, Guid accountId, MarketFilter filter, int pageNumber, int pageSize)
    {
        var configuration = market.Configuration ??= new GlobalMarketConfiguration();
        var found = (await market.Offers.GetOffersAsync(gameContext).ConfigureAwait(false))
            .Where(offer => !configuration.IsExpired(offer.Listing) && filter.Matches(offer))
            .ToList();
        var numbers = new int[Enum.GetValues<MarketItemCategory>().Length];
        numbers[(int)MarketItemCategory.All] = found.Count;
        foreach (var category in found.GroupBy(offer => MarketFilter.GetCategory(offer.Item)))
        {
            numbers[(int)category.Key] = category.Count();
        }

        var shown = found.Where(offer => filter.Category == MarketItemCategory.All || MarketFilter.GetCategory(offer.Item) == filter.Category).ToList();
        var pageCount = (shown.Count + pageSize - 1) / pageSize;
        var shownPage = Math.Clamp(pageNumber, 0, Math.Max(0, pageCount - 1));
        var listings = new List<MarketWindowListing>();
        foreach (var offer in filter.Sort(shown, item => FindDefinition(gameContext, item)?.DropLevel ?? 0).Skip(shownPage * pageSize).Take(pageSize))
        {
            // It may be sold since the list was loaded.
            if (await market.Offers.GetItemAsync(gameContext, offer.Listing.GetId()).ConfigureAwait(false) is { } item)
            {
                listings.Add(new MarketWindowListing(offer.Listing.GetId(), offer.Listing.AccountId == accountId, false, offer.Listing.SellerName, offer.Price, item));
            }
        }

        return new MarketWindowPage(configuration, shownPage, pageCount, numbers, listings);
    }

    private static Item? CreateSoldItem(IGameContext gameContext, MarketItemDescription description)
        => FindDefinition(gameContext, description) is { } definition ? description.CreateItem(definition) : null;

    private static ItemDefinition? FindDefinition(IGameContext gameContext, MarketItemDescription description)
        => gameContext.Configuration.Items.FirstOrDefault(definition => definition.Group == description.Group && definition.Number == description.Number);
}
