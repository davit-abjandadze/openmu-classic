// <copyright file="MarketListingRepository.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.EntityFramework;

using System.Threading;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.Persistence.EntityFramework.Model;

/// <summary>
/// Repository which loads a <see cref="MarketListing"/> with the items of its storage.
/// </summary>
/// <remarks>
/// The registered repository of items only knows the ones which are sold by merchants, because the items of the players are
/// always loaded together with their account.
/// </remarks>
internal class MarketListingRepository : CachingGenericRepository<MarketListing>
{
    private readonly StoredItemRepository _items;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarketListingRepository"/> class.
    /// </summary>
    /// <param name="repositoryProvider">The repository provider.</param>
    /// <param name="loggerFactory">The logger factory.</param>
    public MarketListingRepository(IContextAwareRepositoryProvider repositoryProvider, ILoggerFactory loggerFactory)
        : base(repositoryProvider, loggerFactory)
    {
        this._items = new StoredItemRepository(repositoryProvider, loggerFactory);
    }

    /// <inheritdoc />
    protected override async ValueTask LoadDependentDataAsync(object obj, DbContext currentContext, CancellationToken cancellationToken)
    {
        if (obj is not MarketListing { StorageId: { } storageId } listing
            || await currentContext.Set<ItemStorage>().FindAsync([storageId], cancellationToken).ConfigureAwait(false) is not { } storage)
        {
            return;
        }

        listing.RawStorage = storage;
        var storageOfItem = currentContext.Entry(storage).Collection(s => s.RawItems).Metadata is INavigation navigation
            ? navigation.ForeignKey.Properties[0]
            : throw new InvalidOperationException("The items of a storage have no foreign key.");
        foreach (var item in (await this._items.LoadByPropertyAsync(storageOfItem, storageId, cancellationToken).ConfigureAwait(false)).OfType<Item>())
        {
            if (!storage.RawItems.Contains(item))
            {
                storage.RawItems.Add(item);
            }
        }
    }

    /// <summary>
    /// Loads items without the reference back to their storage, which would load the storage again.
    /// </summary>
    private sealed class StoredItemRepository(IContextAwareRepositoryProvider repositoryProvider, ILoggerFactory loggerFactory)
        : CachingGenericRepository<Item>(repositoryProvider, loggerFactory)
    {
        /// <inheritdoc />
        protected override IEnumerable<INavigation> GetNavigations(EntityEntry entityEntry)
            => base.GetNavigations(entityEntry).Where(navigation => navigation.TargetEntityType.ClrType != typeof(ItemStorage));
    }
}
