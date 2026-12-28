// <copyright file="MarketOfferCache.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

using System.Collections.Concurrent;
using System.Threading;
using MUnique.OpenMU.Persistence;

/// <summary>
/// Keeps the items on sale for a few seconds, so that the players who turn the pages in the game client don't ask the
/// database each time.
/// </summary>
internal sealed class MarketOfferCache
{
    /// <summary>
    /// The maximum number of offers. It's far more than all players can have with the usual limit per account; it only
    /// protects the server.
    /// </summary>
    private const int MaximumOffers = 5000;

    /// <summary>
    /// The changes of this game server are visible at once, this is for the ones of others.
    /// </summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(3);

    private readonly SemaphoreSlim _semaphore = new(1, 1);

    /// <summary>
    /// The items by the identifiers of their listings. An item doesn't change while it's on sale.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, Item> _items = new();

    private IReadOnlyList<MarketOffer> _offers = [];
    private DateTime _validUntilUtc;
    private int _changes;

    /// <summary>
    /// Gets the items on sale, the newest ones first.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <returns>The items on sale.</returns>
    public async ValueTask<IReadOnlyList<MarketOffer>> GetOffersAsync(IGameContext gameContext)
    {
        await this._semaphore.WaitAsync().ConfigureAwait(false);
        try
        {
            if (DateTime.UtcNow < this._validUntilUtc)
            {
                return this._offers;
            }

            var changes = Volatile.Read(ref this._changes);
            using var context = CreateContext(gameContext);
            var listings = await context.GetMarketListingsOnSaleAsync(MaximumOffers).ConfigureAwait(false);
            this._offers = listings.Select(MarketOffer.TryCreate).OfType<MarketOffer>().ToList();
            var ids = this._offers.Select(offer => offer.Listing.GetId()).ToHashSet();
            foreach (var id in this._items.Keys.Where(id => !ids.Contains(id)))
            {
                this._items.TryRemove(id, out _);
            }

            // Something may have been sold in the meantime.
            this._validUntilUtc = DateTime.UtcNow + Lifetime;
            if (changes != Volatile.Read(ref this._changes))
            {
                this._validUntilUtc = default;
            }

            return this._offers;
        }
        finally
        {
            this._semaphore.Release();
        }
    }

    /// <summary>
    /// Gets the item of a listing which is on sale.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="listingId">The identifier of the listing.</param>
    /// <returns>The item, or <c>null</c>, if it isn't on sale anymore. It's only for reading, because it's shared.</returns>
    public async ValueTask<Item?> GetItemAsync(IGameContext gameContext, Guid listingId)
    {
        if (this._items.TryGetValue(listingId, out var known))
        {
            return known;
        }

        using var context = CreateContext(gameContext);
        if (await context.GetByIdAsync<MarketListing>(listingId).ConfigureAwait(false) is not { State: MarketListingState.OnSale } listing
            || listing.Storage?.Items.ToList() is not [{ Definition: not null } item])
        {
            return null;
        }

        return this._items.GetOrAdd(listingId, item);
    }

    /// <summary>
    /// Forgets what is on sale, because it changed.
    /// </summary>
    public void Invalidate()
    {
        Interlocked.Increment(ref this._changes);
        this._validUntilUtc = default;
    }

    private static IPlayerContext CreateContext(IGameContext gameContext)
        => gameContext.PersistenceContextProvider.CreateNewPlayerContext(gameContext.Configuration);
}
