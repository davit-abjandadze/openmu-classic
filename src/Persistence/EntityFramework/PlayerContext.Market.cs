// <copyright file="PlayerContext.Market.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.EntityFramework;

using System.Threading;
using Microsoft.EntityFrameworkCore;
using MUnique.OpenMU.DataModel.Entities;
using Item = MUnique.OpenMU.Persistence.EntityFramework.Model.Item;
using ItemStorage = MUnique.OpenMU.Persistence.EntityFramework.Model.ItemStorage;
using MarketListing = MUnique.OpenMU.Persistence.EntityFramework.Model.MarketListing;

/// <content>
/// The global market.
/// </content>
internal partial class PlayerContext
{
    /// <summary>
    /// The name of the foreign key of an item to its storage, which is a shadow property in this context.
    /// </summary>
    private const string ItemStorageId = "ItemStorageId";

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<DataModel.Entities.MarketListing>> GetMarketListingsOnSaleAsync(int count, CancellationToken cancellationToken = default)
    {
        using var l = await this.LockAsync(cancellationToken).ConfigureAwait(false);
        return await this.Context.Set<MarketListing>().AsNoTracking()
            .Where(listing => listing.State == MarketListingState.OnSale)
            .OrderByDescending(listing => listing.CreatedAt)
            .Take(count)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<DataModel.Entities.MarketListing>> GetMarketListingsOfAccountsAsync(IReadOnlyCollection<Guid> accountIds, MarketListingState? state, CancellationToken cancellationToken = default)
    {
        using var l = await this.LockAsync(cancellationToken).ConfigureAwait(false);
        return await this.Context.Set<MarketListing>().AsNoTracking()
            .Where(listing => accountIds.Contains(listing.AccountId) && (state == null || listing.State == state))
            .OrderByDescending(listing => listing.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<bool> TryAddMarketListingAsync(DataModel.Entities.MarketListing listing, Guid itemId, int? pieces, Guid inventoryId, int maximumListings, CancellationToken cancellationToken = default)
    {
        using var l = await this.LockAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await this.Context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var listingsOfAccount = await this.Context.Set<MarketListing>()
            .CountAsync(other => other.AccountId == listing.AccountId, cancellationToken)
            .ConfigureAwait(false);
        if (listingsOfAccount >= maximumListings || ((MarketListing)listing).RawStorage is not { } storage)
        {
            return false;
        }

        await this.Context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (!await this.TryMoveItemAsync(itemId, pieces, inventoryId, storage.Id, 0, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async ValueTask<bool> TryBuyMarketItemAsync(Guid listingId, MarketPurchase purchase, CancellationToken cancellationToken = default)
    {
        using var l = await this.LockAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await this.Context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // It comes first, because it also locks the row: another buyer waits here, and then finds it sold.
        var soldAt = DateTime.UtcNow;
        var isSold = await this.Context.Set<MarketListing>()
            .Where(listing => listing.Id == listingId && listing.State == MarketListingState.OnSale)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(listing => listing.State, MarketListingState.Sold)
                    .SetProperty(listing => listing.SoldAt, soldAt)
                    .SetProperty(listing => listing.BuyerName, purchase.BuyerName),
                cancellationToken)
            .ConfigureAwait(false) == 1;
        if (!isSold || await this.GetMarketStorageIdAsync(listingId, cancellationToken).ConfigureAwait(false) is not { } storageId)
        {
            return false;
        }

        if (!await this.TryMoveItemAsync(purchase.ItemId, storageId, purchase.InventoryId, purchase.Slot, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        byte paymentSlot = 0;
        foreach (var (itemId, pieces) in purchase.Payment)
        {
            if (!await this.TryMoveItemAsync(itemId, pieces, purchase.InventoryId, storageId, paymentSlot, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            paymentSlot++;
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async ValueTask<bool> TryTakeMarketItemsAsync(Guid listingId, Guid accountId, MarketListingState state, Guid inventoryId, IReadOnlyDictionary<Guid, byte> slots, CancellationToken cancellationToken = default)
    {
        using var l = await this.LockAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await this.Context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // The state doesn't change, but the update locks the row, so that nobody buys the item in the meantime.
        var isLocked = await this.Context.Set<MarketListing>()
            .Where(listing => listing.Id == listingId && listing.AccountId == accountId && listing.State == state)
            .ExecuteUpdateAsync(setters => setters.SetProperty(listing => listing.State, state), cancellationToken)
            .ConfigureAwait(false) == 1;
        if (!isLocked || await this.GetMarketStorageIdAsync(listingId, cancellationToken).ConfigureAwait(false) is not { } storageId)
        {
            return false;
        }

        foreach (var (itemId, slot) in slots)
        {
            if (!await this.TryMoveItemAsync(itemId, storageId, inventoryId, slot, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }
        }

        var isEmpty = !await this.Context.Set<Item>()
            .AnyAsync(item => EF.Property<Guid?>(item, ItemStorageId) == storageId, cancellationToken)
            .ConfigureAwait(false);
        if (isEmpty)
        {
            await this.Context.Set<MarketListing>().Where(listing => listing.Id == listingId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await this.Context.Set<ItemStorage>().Where(storage => storage.Id == storageId).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async ValueTask<bool> IsItemInStorageAsync(Guid itemId, Guid storageId, CancellationToken cancellationToken = default)
    {
        using var l = await this.LockAsync(cancellationToken).ConfigureAwait(false);

        // The update changes nothing, but in contrast to a query it waits for others who change this row.
        return await this.Context.Set<Item>()
            .Where(item => item.Id == itemId && EF.Property<Guid?>(item, ItemStorageId) == storageId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ItemSlot, item => item.ItemSlot), cancellationToken)
            .ConfigureAwait(false) == 1;
    }

    private async ValueTask<Guid?> GetMarketStorageIdAsync(Guid listingId, CancellationToken cancellationToken)
        => await this.Context.Set<MarketListing>()
            .Where(listing => listing.Id == listingId)
            .Select(listing => listing.StorageId)
            .SingleAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <summary>
    /// Moves an item, or only some pieces of a stack, to another storage, if it's still in the expected one.
    /// </summary>
    private ValueTask<bool> TryMoveItemAsync(Guid itemId, int? pieces, Guid fromStorageId, Guid toStorageId, byte slot, CancellationToken cancellationToken)
        => pieces is { } count
            ? this.TrySplitItemAsync(itemId, fromStorageId, toStorageId, slot, count, cancellationToken)
            : this.TryMoveItemAsync(itemId, fromStorageId, toStorageId, slot, cancellationToken);

    /// <summary>
    /// Moves an item to another storage, if it's still in the expected one.
    /// </summary>
    private async ValueTask<bool> TryMoveItemAsync(Guid itemId, Guid fromStorageId, Guid toStorageId, byte slot, CancellationToken cancellationToken)
        => await this.Context.Set<Item>()
            .Where(item => item.Id == itemId && EF.Property<Guid?>(item, ItemStorageId) == fromStorageId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(item => EF.Property<Guid?>(item, ItemStorageId), toStorageId)
                    .SetProperty(item => item.ItemSlot, slot),
                cancellationToken)
            .ConfigureAwait(false) == 1;

    /// <summary>
    /// Takes pieces from a stack, which has more of them, and puts them as a new stack into another storage.
    /// </summary>
    private async ValueTask<bool> TrySplitItemAsync(Guid itemId, Guid fromStorageId, Guid toStorageId, byte slot, int pieces, CancellationToken cancellationToken)
    {
        var stack = this.Context.Set<Item>()
            .Where(item => item.Id == itemId && EF.Property<Guid?>(item, ItemStorageId) == fromStorageId && item.Durability > pieces);
        if (pieces < 1
            || await stack.ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Durability, item => item.Durability - pieces), cancellationToken).ConfigureAwait(false) != 1)
        {
            return false;
        }

        var kind = await this.Context.Set<Item>().AsNoTracking()
            .Where(item => item.Id == itemId)
            .Select(item => new { item.DefinitionId, item.Level })
            .SingleAsync(cancellationToken)
            .ConfigureAwait(false);
        var part = new Item { DefinitionId = kind.DefinitionId, Level = kind.Level, Durability = pieces, ItemSlot = slot };
        var entry = this.Context.Add(part);
        entry.Property<Guid?>(ItemStorageId).CurrentValue = toStorageId;
        return await this.Context.SaveChangesAsync(cancellationToken).ConfigureAwait(false) == 1;
    }
}
