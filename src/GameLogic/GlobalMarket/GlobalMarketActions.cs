// <copyright file="GlobalMarketActions.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

using System.ComponentModel;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Views.Inventory;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;

/// <summary>
/// The actions of the players on the global market.
/// </summary>
/// <remarks>
/// Each action changes the inventory of one player only, while holding the persistence lock of this player. The other
/// player of a sale isn't touched, because it may not be in the game at all: its side is only in the database.
/// <para>
/// First the progress of the player is saved, so that the database contains exactly what the player has. Then the items
/// change their place in the database, all at once or not at all. Only after that succeeded, the inventory in the
/// memory follows, so an item is never at two places, whenever the server stops.
/// </para>
/// </remarks>
public static class GlobalMarketActions
{
    /// <summary>
    /// The healing and mana potions (and the apple, which heals, too). Every shop sells them, so they would only fill the list of the items to sell.
    /// </summary>
    private static readonly IReadOnlySet<ItemIdentifier> PotionsNotForSale = new HashSet<ItemIdentifier>
    {
        ItemConstants.Apple,
        ItemConstants.SmallHealingPotion,
        ItemConstants.MediumHealingPotion,
        ItemConstants.LargeHealingPotion,
        ItemConstants.SmallManaPotion,
        ItemConstants.MediumManaPotion,
        ItemConstants.LargeManaPotion,
    };

    /// <summary>
    /// The result of moving items in the database.
    /// </summary>
    private enum SaveResult
    {
        /// <summary>
        /// The items are at their new place.
        /// </summary>
        Moved,

        /// <summary>
        /// Nothing changed.
        /// </summary>
        Unchanged,

        /// <summary>
        /// The database doesn't answer, so nobody knows where the items are.
        /// </summary>
        Unknown,
    }

    /// <summary>
    /// Gets the items of the inventory which the player can sell.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The items.</returns>
    public static ValueTask<IReadOnlyList<MarketTraderItem>> GetSellableItemsAsync(Player player)
        => player.RunPersistenceExclusiveAsync(() =>
        {
            IReadOnlyList<MarketTraderItem> items = MarketPayment.GetInventoryItems(player)
                .Where(item => IsSellable(player, item))
                .OrderBy(item => item.ItemSlot)
                .Select(item =>
                {
                    var description = MarketItemDescription.Create(item);
                    return new MarketTraderItem(item.GetId(), item.ItemSlot, description.GetVersion(), description.ToJson());
                })
                .ToList();
            return ValueTask.FromResult(items);
        });

    /// <summary>
    /// Determines whether the player does something else, e.g. a trade, so that the inventory can't be changed now.
    /// A trade and a crafting have a backup of the inventory, which would bring back what was sold in the meantime.
    /// In a match of the Olympiad nobody gets help from outside, so no items either.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns><c>true</c>, if the player is busy.</returns>
    public static bool IsBusy(Player player)
        => player.PlayerState.CurrentState != PlayerState.EnteredWorld || player.BackupInventory is not null || player.DuelRoom is { RestrictAssistance: true };

    /// <summary>
    /// Puts an item of the inventory, or some pieces of a stack, on the market.
    /// </summary>
    /// <param name="player">The seller.</param>
    /// <param name="itemId">The identifier of the item.</param>
    /// <param name="itemVersion">The version of the item which was shown to the player.</param>
    /// <param name="price">The amounts by the keys of the currencies, for all pieces together.</param>
    /// <param name="pieces">The number of pieces of a stack which are sold; or <c>null</c>, to sell the whole item.</param>
    /// <returns>The result.</returns>
    public static ValueTask<MarketActionResult> SellAsync(Player player, Guid itemId, string itemVersion, IReadOnlyDictionary<string, int> price, int? pieces = null)
        => RunAsync(player, "sell", async () =>
        {
            if (GlobalMarketPlugIn.GetActive(player.GameContext) is not { } market)
            {
                return MarketActionResult.Closed;
            }

            var configuration = market.Configuration ??= new GlobalMarketConfiguration();
            if (MarketPrice.TryCreate(price, configuration.MaximumAmount) is not { } validPrice)
            {
                return MarketActionResult.InvalidPrice;
            }

            if (MarketPayment.GetInventoryItems(player).FirstOrDefault(i => i.GetId() == itemId) is not { } item
                || !IsSellable(player, item)
                || MarketItemDescription.Create(item) is not { } description
                || description.GetVersion() != itemVersion)
            {
                return MarketActionResult.ItemNotAvailable;
            }

            // All pieces are the whole item, which isn't split then.
            var part = pieces == description.Pieces ? null : pieces;
            if (part is { } count)
            {
                if (count < 1 || !(count < description.Pieces))
                {
                    return MarketActionResult.ItemNotAvailable;
                }

                description = description with { Pieces = count };
            }

            var accountId = player.Account!.GetId();
            var inventoryId = player.SelectedCharacter!.Inventory!.GetId();
            using var context = CreateContext(player);
            var ownListings = await context.GetMarketListingsOfAccountsAsync([accountId], null).ConfigureAwait(false);
            if (ownListings.Count >= configuration.MaximumListings)
            {
                return MarketActionResult.TooManyListings;
            }

            if (!await player.SaveProgressAsync().ConfigureAwait(false))
            {
                return MarketActionResult.Failed;
            }

            var listing = context.CreateNew<MarketListing>();
            listing.AccountId = accountId;
            listing.SellerName = player.Name;
            listing.Price = validPrice.ToString();
            listing.ItemDescription = description.ToJson();
            listing.CreatedAt = DateTime.UtcNow;
            listing.Storage = context.CreateNew<ItemStorage>();
            var result = await SaveAsync(
                player,
                () => context.TryAddMarketListingAsync(listing, itemId, part, inventoryId, configuration.MaximumListings),
                async check =>
                {
                    // The rest of a stack stays where it is, but asking for it waits until the transaction is over.
                    var isInInventory = await check.IsItemInStorageAsync(itemId, inventoryId).ConfigureAwait(false);
                    return part is null ? !isInInventory : await check.GetByIdAsync<MarketListing>(listing.GetId()).ConfigureAwait(false) is not null;
                }).ConfigureAwait(false);
            if (result != SaveResult.Moved)
            {
                return GetFailure(result, MarketActionResult.ItemNotAvailable);
            }

            player.Logger.LogInformation("{Player} put {Item} [{ItemId}], pieces: {Pieces}, on the global market for {Price}, listing {ListingId}.", player, item, itemId, description.Pieces, listing.Price, listing.GetId());
            return await CompleteAsync(player, () => RemoveAsync(player, item, part)).ConfigureAwait(false);
        });

    /// <summary>
    /// Buys an item.
    /// </summary>
    /// <param name="player">The buyer.</param>
    /// <param name="listingId">The identifier of the listing.</param>
    /// <returns>The result.</returns>
    public static async ValueTask<MarketActionResult> BuyAsync(Player player, Guid listingId)
    {
        MarketSale? sale = null;
        var result = await RunAsync(player, "buy", async () =>
        {
            if (GlobalMarketPlugIn.GetActive(player.GameContext) is not { } market)
            {
                return MarketActionResult.Closed;
            }

            using var context = CreateContext(player);
            var listing = await context.GetByIdAsync<MarketListing>(listingId).ConfigureAwait(false);
            if (listing is not { State: MarketListingState.OnSale }
                || (market.Configuration ??= new GlobalMarketConfiguration()).IsExpired(listing)
                || listing.Storage?.Items.ToList() is not [{ Definition: not null } item]
                || MarketPrice.TryParse(listing.Price) is not { } price)
            {
                return MarketActionResult.ListingNotAvailable;
            }

            if (listing.AccountId == player.Account!.GetId())
            {
                return MarketActionResult.OwnListing;
            }

            var (payment, paymentResult) = MarketPayment.Select(player, price);
            if (payment is null)
            {
                return paymentResult;
            }

            // The payment leaves the inventory at the same time, but it isn't counted as free space.
            if (player.Inventory!.CheckInvSpace(item) is not { } slot)
            {
                return MarketActionResult.InventoryFull;
            }

            if (!await player.SaveProgressAsync().ConfigureAwait(false))
            {
                return MarketActionResult.Failed;
            }

            var inventoryId = player.SelectedCharacter!.Inventory!.GetId();
            var purchase = new MarketPurchase(
                item.GetId(),
                player.Name,
                inventoryId,
                slot,
                payment.Items.Select(paid => new MarketPaymentItem(paid.Item.GetId(), paid.Pieces)).ToList());
            var saved = await SaveAsync(
                player,
                () => context.TryBuyMarketItemAsync(listingId, purchase),
                check => check.IsItemInStorageAsync(item.GetId(), inventoryId)).ConfigureAwait(false);
            if (saved != SaveResult.Moved)
            {
                return GetFailure(saved, MarketActionResult.ListingNotAvailable);
            }

            sale = new MarketSale(player, item, listing, price);
            player.Logger.LogInformation("{Player} bought {Item} [{ItemId}] of {Seller} on the global market for {Price}, listing {ListingId}.", player, item, item.GetId(), listing.SellerName, listing.Price, listingId);
            return await CompleteAsync(player, async () =>
            {
                foreach (var (paidItem, pieces) in payment.Items)
                {
                    await RemoveAsync(player, paidItem, pieces).ConfigureAwait(false);
                }

                await AddAsync(player, context, item, slot).ConfigureAwait(false);
            }).ConfigureAwait(false);
        }).ConfigureAwait(false);

        if (sale is not null && player.GameContext.PlugInManager.GetPlugInPoint<IMarketSalePlugIn>() is { } salePlugIn)
        {
            await salePlugIn.ItemSoldAsync(sale).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>
    /// Takes the content of an own listing into the inventory, as far as it fits: the item, if it's still on sale, or the payment.
    /// It's also possible while the market is closed.
    /// </summary>
    /// <param name="player">The seller.</param>
    /// <param name="listingId">The identifier of the listing.</param>
    /// <returns>The result; <see cref="MarketActionResult.InventoryFull"/>, if something is still on the market.</returns>
    public static ValueTask<MarketActionResult> TakeAsync(Player player, Guid listingId)
        => RunAsync(player, "take", async () =>
        {
            using var context = CreateContext(player);
            var listing = await context.GetByIdAsync<MarketListing>(listingId).ConfigureAwait(false);
            if (listing?.Storage is not { } storage || listing.AccountId != player.Account!.GetId())
            {
                return MarketActionResult.ListingNotAvailable;
            }

            var items = storage.Items.OrderBy(item => item.ItemSlot).ToList();
            var slots = FindSlots(player, items);
            if (slots.Count == 0 && items.Count > 0)
            {
                return MarketActionResult.InventoryFull;
            }

            if (!await player.SaveProgressAsync().ConfigureAwait(false))
            {
                return MarketActionResult.Failed;
            }

            var inventoryId = player.SelectedCharacter!.Inventory!.GetId();
            var saved = await SaveAsync(
                player,
                () => context.TryTakeMarketItemsAsync(listingId, listing.AccountId, listing.State, inventoryId, slots.ToDictionary(slot => slot.Key.GetId(), slot => slot.Value)),
                async check => slots.Count == 0 || await check.IsItemInStorageAsync(slots.First().Key.GetId(), inventoryId).ConfigureAwait(false)).ConfigureAwait(false);
            if (saved != SaveResult.Moved)
            {
                return GetFailure(saved, MarketActionResult.ListingNotAvailable);
            }

            return await CompleteAsync(
                player,
                async () =>
                {
                    foreach (var (item, slot) in slots)
                    {
                        player.Logger.LogInformation("{Player} got {Item} [{ItemId}] from the global market, listing {ListingId} ({State}).", player, item, item.GetId(), listingId, listing.State);
                        await AddAsync(player, context, item, slot).ConfigureAwait(false);
                    }
                },
                slots.Count < items.Count ? MarketActionResult.InventoryFull : MarketActionResult.Success).ConfigureAwait(false);
        });

    private static bool IsSellable(Player player, Item item)
    {
        if (item.Definition is not { IsTradable: true, IsPersonalStoreSellable: true, IsBoundToCharacter: false } definition
            || PotionsNotForSale.Contains(new ItemIdentifier(definition.Number, definition.Group)))
        {
            return false;
        }

        // What isn't allowed to get into a personal store, e.g. the lent weapon of a hero, can't be sold here either.
        var movingArgs = new CancelEventArgs();
        player.GameContext.PlugInManager.GetPlugInPoint<IItemMovingPlugIn>()?.ItemMoving(player, item, Storages.PersonalStore, InventoryConstants.FirstStoreItemSlotIndex, movingArgs);
        return !movingArgs.Cancel;
    }

    private static IPlayerContext CreateContext(Player player)
        => player.GameContext.PersistenceContextProvider.CreateNewPlayerContext(player.GameContext.Configuration);

    /// <summary>
    /// Runs an action while nothing else can change or save the player.
    /// </summary>
    private static async ValueTask<MarketActionResult> RunAsync(Player player, string actionName, Func<ValueTask<Outcome>> action)
    {
        try
        {
            var outcome = await player.RunPersistenceExclusiveAsync<Outcome>(async () =>
            {
                if (player.SelectedCharacter?.Inventory is null || player.Inventory is null || player.Account is null || player.IsTemplatePlayer)
                {
                    return MarketActionResult.NotInGame;
                }

                return IsBusy(player) ? MarketActionResult.Busy : await action().ConfigureAwait(false);
            }).ConfigureAwait(false);
            if (outcome.IsMemoryWrong)
            {
                // The inventory is loaded again with the next login. The database is right.
                await player.DisconnectAsync("the inventory has to be loaded again after a failed market action").ConfigureAwait(false);
            }

            if (outcome.Result is MarketActionResult.Success or MarketActionResult.InventoryFull or MarketActionResult.ListingNotAvailable)
            {
                GlobalMarketPlugIn.GetActive(player.GameContext)?.Offers.Invalidate();
            }

            return outcome.Result;
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Couldn't {Action} on the global market for {Player}.", actionName, player);
            return MarketActionResult.Failed;
        }
    }

    /// <summary>
    /// Moves the items in the database.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="move">Moves the items.</param>
    /// <param name="isMoved">Checks where the items are, when the answer of the database got lost.</param>
    /// <returns>The result.</returns>
    private static async ValueTask<SaveResult> SaveAsync(Player player, Func<ValueTask<bool>> move, Func<IPlayerContext, ValueTask<bool>> isMoved)
    {
        try
        {
            return await move().ConfigureAwait(false) ? SaveResult.Moved : SaveResult.Unchanged;
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Couldn't move the items of {Player} on the global market.", player);
        }

        try
        {
            using var context = CreateContext(player);
            return await isMoved(context).ConfigureAwait(false) ? SaveResult.Moved : SaveResult.Unchanged;
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Couldn't check where the items of {Player} are.", player);
            return SaveResult.Unknown;
        }
    }

    /// <summary>
    /// Makes the same change to the inventory in the memory which was made in the database.
    /// </summary>
    private static async ValueTask<Outcome> CompleteAsync(Player player, Func<ValueTask> change, MarketActionResult result = MarketActionResult.Success)
    {
        try
        {
            await change().ConfigureAwait(false);
            return result;
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Couldn't change the inventory of {Player} after an action on the global market.", player);
            return new Outcome(result, true);
        }
    }

    private static Outcome GetFailure(SaveResult result, MarketActionResult reason)
        => result == SaveResult.Unknown ? new Outcome(MarketActionResult.Failed, true) : reason;

    /// <summary>
    /// Removes an item, or only some pieces of a stack, from the inventory.
    /// </summary>
    private static async ValueTask RemoveAsync(Player player, Item item, int? pieces)
    {
        if (pieces is { } count)
        {
            item.Durability -= count;
            await player.InvokeViewPlugInAsync<IItemDurabilityChangedPlugIn>(p => p.ItemDurabilityChangedAsync(item, false)).ConfigureAwait(false);
            return;
        }

        var slot = item.ItemSlot;
        await player.Inventory!.RemoveItemAsync(item).ConfigureAwait(false);
        player.PersistenceContext.Detach(item);
        await player.InvokeViewPlugInAsync<IItemRemovedPlugIn>(p => p.RemoveItemAsync(slot)).ConfigureAwait(false);
    }

    private static async ValueTask AddAsync(Player player, IPlayerContext source, Item item, byte slot)
    {
        source.Detach(item);

        // It has to be tracked before it gets into the inventory, so that the next save knows its place.
        player.PersistenceContext.AttachWithoutParent(item);
        if (!await player.Inventory!.AddItemAsync(slot, item).ConfigureAwait(false))
        {
            // Shouldn't happen, because the slot was free.
            player.PersistenceContext.Detach(item);
            throw new InvalidOperationException($"The slot {slot} isn't free anymore for {item}.");
        }

        await player.InvokeViewPlugInAsync<IItemAppearPlugIn>(p => p.ItemAppearAsync(item)).ConfigureAwait(false);
    }

    /// <summary>
    /// Finds free slots for the content of a listing. That's one item of any size, or a payment, whose items take one slot each.
    /// </summary>
    private static Dictionary<Item, byte> FindSlots(Player player, IReadOnlyList<Item> items)
    {
        if (items is [{ Definition: not null } single])
        {
            return player.Inventory!.CheckInvSpace(single) is { } slot ? new() { [single] = slot } : [];
        }

        return items
            .Where(item => item.Definition is { Width: 1, Height: 1 })
            .Zip(player.Inventory!.FreeSlots)
            .ToDictionary(pair => pair.First, pair => pair.Second);
    }

    /// <summary>
    /// The outcome of an action.
    /// </summary>
    /// <param name="Result">The result.</param>
    /// <param name="IsMemoryWrong">If set to <c>true</c>, the inventory in the memory may differ from the one in the database.</param>
    private readonly record struct Outcome(MarketActionResult Result, bool IsMemoryWrong = false)
    {
        public static implicit operator Outcome(MarketActionResult result) => new(result);
    }
}
