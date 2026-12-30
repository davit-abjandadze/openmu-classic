// <copyright file="PlayerInMemoryContext.Market.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.InMemory;

using System.Runtime.CompilerServices;
using System.Threading;
using MUnique.OpenMU.DataModel.Entities;
using Nito.AsyncEx;
using MarketListing = MUnique.OpenMU.Persistence.BasicModel.MarketListing;

/// <content>
/// The global market.
/// </content>
/// <remarks>
/// The game shares its objects with this database, so only the storages of the market are changed here:
/// the game itself changes the inventory of the player after each of these methods.
/// </remarks>
public partial class PlayerInMemoryContext
{
    // All contexts of one in-memory database share this lock.
    private static readonly ConditionalWeakTable<InMemoryRepositoryProvider, AsyncLock> MarketLocks = new();

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<DataModel.Entities.MarketListing>> GetMarketListingsOnSaleAsync(int count, CancellationToken cancellationToken = default)
        => (await this.GetMarketListingsAsync(cancellationToken).ConfigureAwait(false))
            .Where(listing => listing.State == MarketListingState.OnSale)
            .Take(count)
            .ToList();

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<DataModel.Entities.MarketListing>> GetMarketListingsOfAccountsAsync(IReadOnlyCollection<Guid> accountIds, MarketListingState? state, CancellationToken cancellationToken = default)
        => (await this.GetMarketListingsAsync(cancellationToken).ConfigureAwait(false))
            .Where(listing => accountIds.Contains(listing.AccountId) && (state is null || listing.State == state))
            .ToList();

    /// <inheritdoc />
    public async ValueTask<bool> TryAddMarketListingAsync(DataModel.Entities.MarketListing listing, Guid itemId, int? pieces, Guid inventoryId, int maximumListings, CancellationToken cancellationToken = default)
    {
        using var l = await MarketLocks.GetValue(this.Provider, _ => new AsyncLock()).LockAsync(cancellationToken).ConfigureAwait(false);
        var others = await this.GetMarketListingsOfAccountsAsync([listing.AccountId], null, cancellationToken).ConfigureAwait(false);
        if (others.Count(other => other != listing) >= maximumListings
            || await this.FindItemAsync(itemId, inventoryId, cancellationToken).ConfigureAwait(false) is not { } item
            || item.Durability <= pieces)
        {
            await this.DeleteAsync(listing).ConfigureAwait(false);
            return false;
        }

        listing.Storage!.Items.Add(pieces is { } count ? this.CreatePart(item, count) : item);
        return true;
    }

    /// <inheritdoc />
    public async ValueTask<bool> TryBuyMarketItemAsync(Guid listingId, MarketPurchase purchase, CancellationToken cancellationToken = default)
    {
        using var l = await MarketLocks.GetValue(this.Provider, _ => new AsyncLock()).LockAsync(cancellationToken).ConfigureAwait(false);
        var listing = await this.GetByIdAsync<DataModel.Entities.MarketListing>(listingId, cancellationToken).ConfigureAwait(false);
        if (listing is not { State: MarketListingState.OnSale, Storage: { } storage })
        {
            return false;
        }

        var payment = new List<Item>();
        foreach (var (itemId, pieces) in purchase.Payment)
        {
            if (await this.FindItemAsync(itemId, purchase.InventoryId, cancellationToken).ConfigureAwait(false) is not { } item
                || item.Durability <= pieces)
            {
                return false;
            }

            payment.Add(pieces is { } count ? this.CreatePart(item, count) : item);
        }

        (listing.State, listing.SoldAt, listing.BuyerName) = (MarketListingState.Sold, DateTime.UtcNow, purchase.BuyerName);
        storage.Items.Clear();
        payment.ForEach(storage.Items.Add);
        return true;
    }

    /// <inheritdoc />
    public async ValueTask<bool> TryTakeMarketItemsAsync(Guid listingId, Guid accountId, MarketListingState state, Guid inventoryId, IReadOnlyDictionary<Guid, byte> slots, CancellationToken cancellationToken = default)
    {
        using var l = await MarketLocks.GetValue(this.Provider, _ => new AsyncLock()).LockAsync(cancellationToken).ConfigureAwait(false);
        var listing = await this.GetByIdAsync<DataModel.Entities.MarketListing>(listingId, cancellationToken).ConfigureAwait(false);
        if (listing?.Storage is not { } storage || listing.AccountId != accountId || listing.State != state)
        {
            return false;
        }

        foreach (var item in storage.Items.Where(item => slots.ContainsKey(item.GetId())).ToList())
        {
            storage.Items.Remove(item);
        }

        if (storage.Items.Count == 0)
        {
            await this.DeleteAsync(listing).ConfigureAwait(false);
        }

        return true;
    }

    /// <inheritdoc />
    public async ValueTask<bool> IsItemInStorageAsync(Guid itemId, Guid storageId, CancellationToken cancellationToken = default)
        => await this.FindItemAsync(itemId, storageId, cancellationToken).ConfigureAwait(false) is not null;

    private Item CreatePart(Item stack, int pieces)
    {
        var part = this.CreateNew<Item>();
        part.Definition = stack.Definition;
        part.Level = stack.Level;
        part.Durability = pieces;
        return part;
    }

    private async ValueTask<Item?> FindItemAsync(Guid itemId, Guid storageId, CancellationToken cancellationToken)
    {
        var storage = await this.GetByIdAsync<ItemStorage>(storageId, cancellationToken).ConfigureAwait(false);
        return storage?.Items.FirstOrDefault(item => item.GetId() == itemId);
    }

    private async ValueTask<IEnumerable<MarketListing>> GetMarketListingsAsync(CancellationToken cancellationToken)
        => (await this.Provider.GetRepository<MarketListing>().GetAllAsync(cancellationToken).ConfigureAwait(false))
            .OrderByDescending(listing => listing.CreatedAt);
}
