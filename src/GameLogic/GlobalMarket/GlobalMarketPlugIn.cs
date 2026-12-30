// <copyright file="GlobalMarketPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Opens the global market, and delivers the payments of sold items and the items which weren't sold in time to the
/// sellers who are in the game.
/// </summary>
/// <remarks>
/// When it's deactivated, nobody can sell or buy anything. The sellers can still take their items and payments back.
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.GlobalMarketPlugIn_Name), Description = nameof(PlugInResources.GlobalMarketPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("C8D3A6E1-52F4-4B0E-8E0D-6A7B0D2F4C95")]
public class GlobalMarketPlugIn : IPeriodicTaskPlugIn, ISupportCustomConfiguration<GlobalMarketConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <summary>
    /// The time of the next delivery for each game server, because the servers of a process share this plugin.
    /// </summary>
    private readonly ConditionalWeakTable<GameContext, StrongBox<DateTime>> _nextRunsUtc = new();

    /// <summary>
    /// The listings about which a player was told already, so that waiting items and payments don't repeat the messages.
    /// </summary>
    private readonly ConditionalWeakTable<Player, HashSet<Guid>> _toldListings = new();

    /// <inheritdoc />
    public GlobalMarketConfiguration? Configuration { get; set; }

    /// <summary>
    /// Gets the items on sale, for the window in the game client.
    /// </summary>
    internal MarketOfferCache Offers { get; } = new();

    /// <summary>
    /// Gets the active instance of this plug-in of the game, if there is one.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <returns>The active instance, or <c>null</c> when it's deactivated.</returns>
    public static GlobalMarketPlugIn? GetActive(IGameContext gameContext)
        => gameContext.PlugInManager.GetActivePlugInsOf<IPeriodicTaskPlugIn>().OfType<GlobalMarketPlugIn>().FirstOrDefault();

    /// <inheritdoc />
    public async ValueTask ExecuteTaskAsync(GameContext gameContext)
    {
        if (this._nextRunsUtc.TryGetValue(gameContext, out var nextRunUtc) && DateTime.UtcNow < nextRunUtc.Value)
        {
            return;
        }

        var configuration = this.Configuration ??= new GlobalMarketConfiguration();
        this._nextRunsUtc.AddOrUpdate(gameContext, new StrongBox<DateTime>(DateTime.UtcNow + configuration.DeliveryInterval));

        try
        {
            var sellers = (await gameContext.GetPlayersAsync().ConfigureAwait(false))
                .Where(player => player is { Account: { IsTemplate: false }, SelectedCharacter: not null })
                .DistinctBy(player => player.Account!.GetId())
                .ToDictionary(player => player.Account!.GetId());
            if (sellers.Count == 0)
            {
                return;
            }

            IReadOnlyList<MarketListing> listings;
            using (var context = gameContext.PersistenceContextProvider.CreateNewPlayerContext(gameContext.Configuration))
            {
                listings = await context.GetMarketListingsOfAccountsAsync(sellers.Keys, null).ConfigureAwait(false);
            }

            foreach (var listing in listings.Where(listing => listing.State == MarketListingState.Sold || configuration.IsExpired(listing)))
            {
                await this.DeliverAsync(sellers[listing.AccountId], listing).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            gameContext.LoggerFactory.CreateLogger<GlobalMarketPlugIn>().LogError(ex, "Error when delivering the payments and items of the global market.");
        }
    }

    /// <inheritdoc />
    public void ForceStart()
    {
        this._nextRunsUtc.Clear();
    }

    /// <inheritdoc />
    public object CreateDefaultConfig() => new GlobalMarketConfiguration();

    private async ValueTask DeliverAsync(Player seller, MarketListing listing)
    {
        var result = await GlobalMarketActions.TakeAsync(seller, listing.GetId()).ConfigureAwait(false);
        if (result is not (MarketActionResult.Success or MarketActionResult.InventoryFull)
            || !this._toldListings.GetOrCreateValue(seller).Add(listing.GetId()))
        {
            return;
        }

        var isInventoryFull = result == MarketActionResult.InventoryFull;
        var itemName = MarketItemDescription.FromJson(listing.ItemDescription)?.Name ?? string.Empty;
        if (listing.State != MarketListingState.Sold)
        {
            await seller.ShowLocalizedBlueMessageAsync(isInventoryFull ? nameof(PlayerMessage.MarketItemWaits) : nameof(PlayerMessage.MarketItemReturned), itemName).ConfigureAwait(false);
            return;
        }

        await seller.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.MarketItemSold), itemName, listing.BuyerName).ConfigureAwait(false);
        if (isInventoryFull)
        {
            await seller.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.MarketPaymentWaits)).ConfigureAwait(false);
        }
    }
}
