// <copyright file="BuyRequestAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.PlayerStore;

using MUnique.OpenMU.GameLogic.PlayerShopCurrencies;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.TradeLog;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.Inventory;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Action to buy an item from another player shop.
/// </summary>
public class BuyRequestAction
{
    /// <summary>
    /// The maximum time to wait until nothing else changes or saves one of both players.
    /// </summary>
    private static readonly TimeSpan MaximumWait = TimeSpan.FromSeconds(5);

    private readonly CloseStoreAction _closeStoreAction = new();

    /// <summary>
    /// Buys the item from another player shop.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="requestedPlayer">The requested player.</param>
    /// <param name="slot">The slot.</param>
    public async ValueTask BuyItemAsync(Player player, Player requestedPlayer, byte slot)
    {
        using var loggerScope = player.Logger.BeginScope(this.GetType());
        if (requestedPlayer.IsTemplatePlayer || player.IsTemplatePlayer || requestedPlayer == player)
        {
            await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(requestedPlayer, ItemBuyResult.ItemBlock, null)).ConfigureAwait(false);
            return;
        }

        if (slot < InventoryConstants.FirstStoreItemSlotIndex)
        {
            player.Logger.LogWarning("Store Slot too low: {0}, possible hacker", slot);
            await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(requestedPlayer, ItemBuyResult.InvalidShopSlot, null)).ConfigureAwait(false);
            return;
        }

        // Checked without a lock first, so that a request which is refused anyway doesn't have to wait.
        if (await this.CheckOfferAsync(player, requestedPlayer, slot).ConfigureAwait(false) is not { } offer)
        {
            return;
        }

        PlayerDeal? sale = null;
        var isFinished = await player.TryRunPersistenceExclusiveWithAsync(
            requestedPlayer,
            async () => sale = await this.BuyItemExclusiveAsync(player, requestedPlayer, slot, offer.Price).ConfigureAwait(false),
            MaximumWait).ConfigureAwait(false);
        if (!isFinished)
        {
            player.Logger.LogWarning("The purchase of {item} by {buyer} was cancelled, because the seller {seller} or the buyer was busy for too long.", offer.Item, player, requestedPlayer);
            await this.ShowPurchaseFailedAsync(player, requestedPlayer, ItemBuyResult.InTransaction).ConfigureAwait(false);
            return;
        }

        if (sale is null)
        {
            return;
        }

        if (player.GameContext.PlugInManager.GetPlugInPoint<IPlayerDealPlugIn>() is { } dealPlugIn)
        {
            await dealPlugIn.DealFinishedAsync(sale).ConfigureAwait(false);
        }

        if (requestedPlayer.ShopStorage?.Items.Any() ?? false)
        {
            // this update may be sent to other players as well which are currently looking at the store
            await player.InvokeViewPlugInAsync<Views.PlayerShop.IShowShopItemListPlugIn>(p => p.ShowShopItemListAsync(requestedPlayer, true)).ConfigureAwait(false);
        }
        else
        {
            await this._closeStoreAction.CloseStoreAsync(requestedPlayer).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Determines whether the player is trading or crafting. Then a backup of the inventory and the zen exists, which is
    /// restored when that's cancelled. It would bring back what the player sold or paid in the meantime.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns><c>true</c>, if the player can't buy or sell now.</returns>
    private static bool IsInTransaction(Player player)
    {
        var state = player.PlayerState.CurrentState;
        return player.BackupInventory is not null || state == PlayerState.TradeOpened || state == PlayerState.TradeButtonPressed;
    }

    private static bool IsInGame(Player player) => player.IsConnected && player.SelectedCharacter is not null;

    /// <summary>
    /// Checks whether the player can buy the item of the slot, and tells the player when that's not the case.
    /// </summary>
    /// <param name="player">The buyer.</param>
    /// <param name="requestedPlayer">The seller.</param>
    /// <param name="slot">The slot of the item in the store.</param>
    /// <returns>The item, its price and the free slot in the inventory of the buyer; <c>null</c>, if it can't be bought.</returns>
    private async ValueTask<(Item Item, ShopPrice Price, byte FreeSlot)?> CheckOfferAsync(Player player, Player requestedPlayer, byte slot)
    {
        if (requestedPlayer.ShopStorage is not { StoreOpen: true } store)
        {
            player.Logger.LogDebug("Store not open, Character {0}", requestedPlayer.SelectedCharacter?.Name);
            await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(requestedPlayer, ItemBuyResult.ShopNotOpened, null)).ConfigureAwait(false);
            return null;
        }

        if (IsInTransaction(player) || IsInTransaction(requestedPlayer))
        {
            player.Logger.LogInformation("{buyer} can't buy from {seller} now, because one of them is trading or crafting.", player, requestedPlayer);
            await this.ShowPurchaseFailedAsync(player, requestedPlayer, ItemBuyResult.InTransaction).ConfigureAwait(false);
            return null;
        }

        var item = store.GetItem(slot);
        if (item?.GetStorePrice() is not { } price)
        {
            player.Logger.LogDebug("Item unavailable, Slot {0}", slot);
            await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(requestedPlayer, ItemBuyResult.NameMismatchOrPriceMissing, null)).ConfigureAwait(false);
            return null;
        }

        // Checked here, and not only when the item is moved into the store: the store may
        // contain it since before the item rules existed.
        if (item.Definition is { IsPersonalStoreSellable: false })
        {
            player.Logger.LogWarning(
                "Player {0} tried to buy {1} from the store of {2}, which its item definition doesn't allow to sell in a personal store.",
                player,
                item,
                requestedPlayer);
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemCannotBeSoldInPersonalStore)).ConfigureAwait(false);
            await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(requestedPlayer, ItemBuyResult.ItemBlock, null)).ConfigureAwait(false);
            return null;
        }

        if (price.Kind != ShopPriceKind.Zen && !player.SupportsShopCurrencies())
        {
            // The client can't show such items, so it should never request them.
            player.Logger.LogWarning("Player {0} tried to buy {1} with a price in {2} from the store of {3}, which its client can't show.", player, item, price.Kind, requestedPlayer);
            await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(requestedPlayer, ItemBuyResult.ItemBlock, null)).ConfigureAwait(false);
            return null;
        }

        if (!ShopPrices.IsAllowed(player.GameContext, price))
        {
            player.Logger.LogDebug("The price of item {0} isn't allowed.", item);
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PlayerShopCurrencyNotAllowed), player.GetCurrencyName(price)).ConfigureAwait(false);
            await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(requestedPlayer, ItemBuyResult.ItemBlock, null)).ConfigureAwait(false);
            return null;
        }

        var fundsResult = ShopPrices.GetExchange(price.Kind).CheckFunds(player, price);
        if (fundsResult != ShopPaymentResult.Success)
        {
            await this.ShowPaymentFailedAsync(player, requestedPlayer, price, fundsResult).ConfigureAwait(false);
            return null;
        }

        // Check Inv Space
        if (player.Inventory?.CheckInvSpace(item) is not { } freeSlot)
        {
            await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(requestedPlayer, ItemBuyResult.MoneyOverflowOrNotEnoughSpace, null)).ConfigureAwait(false);
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.InventoryNotEnoughSpace)).ConfigureAwait(false);
            return null;
        }

        return (item, price, freeSlot);
    }

    /// <summary>
    /// Buys the item while holding the persistence locks of both players.
    /// </summary>
    /// <param name="player">The buyer.</param>
    /// <param name="requestedPlayer">The seller.</param>
    /// <param name="slot">The slot of the item in the store.</param>
    /// <param name="requestedPrice">The price for which the buyer requested the item.</param>
    /// <returns>The sale; <c>null</c>, if the item wasn't sold.</returns>
    private async ValueTask<PlayerDeal?> BuyItemExclusiveAsync(Player player, Player requestedPlayer, byte slot, ShopPrice requestedPrice)
    {
        if (!IsInGame(player) || !IsInGame(requestedPlayer))
        {
            // Then the progress may have been saved for the last time already.
            await this.ShowPurchaseFailedAsync(player, requestedPlayer, ItemBuyResult.NotAvailable).ConfigureAwait(false);
            return null;
        }

        // Whole items are paid. Nobody loses anything if the purchase fails afterwards: the jewels just lie apart then.
        if (requestedPrice.Kind == ShopPriceKind.Item
            && !IsInTransaction(player)
            && requestedPlayer.ShopStorage?.GetItem(slot) is { } requestedItem
            && !await ItemShopCurrencyExchange.TrySplitForPriceAsync(player, requestedPrice, requestedItem).ConfigureAwait(false))
        {
            await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(requestedPlayer, ItemBuyResult.MoneyOverflowOrNotEnoughSpace, null)).ConfigureAwait(false);
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.InventoryNotEnoughSpace)).ConfigureAwait(false);
            return null;
        }

        // The purchase moves rows of the database from one player to the other, so the item and the items of
        // the price must exist there, with all of their options. An item which was just picked up doesn't yet.
        // Nothing has been changed so far. The store isn't locked meanwhile, because it's checked again afterwards.
        if (!await this.TrySaveAsync(requestedPlayer).ConfigureAwait(false) || !await this.TrySaveAsync(player).ConfigureAwait(false))
        {
            await this.ShowPurchaseFailedAsync(player, requestedPlayer, ItemBuyResult.Undefined).ConfigureAwait(false);
            return null;
        }

        using var storeLock = await requestedPlayer.ShopStorage!.StoreLock.LockAsync().ConfigureAwait(false);

        // Everything is checked again: the persistence lock of the buyer was released before both were taken.
        if (await this.CheckOfferAsync(player, requestedPlayer, slot).ConfigureAwait(false) is not var (item, price, freeSlot))
        {
            return null;
        }

        if (price.Amount != requestedPrice.Amount || !price.HasSameCurrency(requestedPrice))
        {
            // The seller can't change prices while the store is open, but the slot may contain another item by now.
            player.Logger.LogDebug("The price of the item changed, Slot {0}", slot);
            await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(requestedPlayer, ItemBuyResult.NameMismatchOrPriceMissing, null)).ConfigureAwait(false);
            return null;
        }

        if (!IsInGame(player) || !IsInGame(requestedPlayer))
        {
            // One of them left while the progress was saved. A player without a character can't receive zen.
            await this.ShowPurchaseFailedAsync(player, requestedPlayer, ItemBuyResult.NotAvailable).ConfigureAwait(false);
            return null;
        }

        player.Logger.LogDebug("BuyRequest, Item Price: {0} {1}", price.Amount, price.PriceItem?.ToString() ?? price.CoinType?.ToString() ?? "zen");
        using var itemContext = requestedPlayer.GameContext.PersistenceContextProvider.CreateNewTradeContext();
        var purchase = new ShopPurchase(player, requestedPlayer, price, itemContext);
        var exchange = ShopPrices.GetExchange(price.Kind);
        itemContext.Attach(item);
        var paymentResult = await exchange.TryPayAsync(purchase).ConfigureAwait(false);
        if (paymentResult != ShopPaymentResult.Success)
        {
            await this.ShowPaymentFailedAsync(player, requestedPlayer, price, paymentResult).ConfigureAwait(false);
            return null;
        }

        if (!await this.TryHandOverAsync(purchase, item, freeSlot).ConfigureAwait(false))
        {
            await this.UndoAsync(purchase, exchange, item, slot).ConfigureAwait(false);
            await this.ShowPurchaseFailedAsync(player, requestedPlayer, ItemBuyResult.Undefined).ConfigureAwait(false);
            return null;
        }

        // From here on the item is sold, whatever happens.
        this.TakeOver(player, item);
        foreach (var (paymentItem, _) in purchase.PaymentItems)
        {
            this.TakeOver(requestedPlayer, paymentItem);
        }

        await exchange.NotifySellerAsync(purchase).ConfigureAwait(false);
        await requestedPlayer.InvokeViewPlugInAsync<IItemSoldByPlayerShopPlugIn>(p => p.ItemSoldByPlayerShopAsync(slot, player)).ConfigureAwait(false);
        await requestedPlayer.InvokeViewPlugInAsync<IItemRemovedPlugIn>(p => p.RemoveItemAsync(slot)).ConfigureAwait(false);
        await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(requestedPlayer, ItemBuyResult.Success, item)).ConfigureAwait(false);
        await exchange.NotifyBuyerAsync(purchase).ConfigureAwait(false);

        player.GameContext.PlugInManager.GetPlugInPoint<IItemSoldToOtherPlayerPlugIn>()?.ItemSold(requestedPlayer, item, player);
        return new PlayerDeal(
            true,
            new PlayerDealShare(requestedPlayer, [item], 0),
            new PlayerDealShare(
                player,
                purchase.PaymentItems.Select(payment => payment.Item).ToList(),
                price.Kind == ShopPriceKind.Zen ? price.Amount : 0,
                price.Kind == ShopPriceKind.AccountCoin ? price.Amount : 0,
                price.CoinType));
    }

    /// <summary>
    /// Moves the paid item to the buyer and saves the new owners of the item and of the items of the price.
    /// </summary>
    /// <param name="purchase">The purchase.</param>
    /// <param name="item">The sold item.</param>
    /// <param name="freeSlot">The free slot in the inventory of the buyer.</param>
    /// <returns><c>true</c>, if it's saved; otherwise, everything must be undone.</returns>
    private async ValueTask<bool> TryHandOverAsync(ShopPurchase purchase, Item item, byte freeSlot)
    {
        var (buyer, seller) = (purchase.Buyer, purchase.Seller);
        try
        {
            await seller.ShopStorage!.RemoveItemAsync(item).ConfigureAwait(false);
            item.ItemSlot = freeSlot;
            item.SetStorePrice(null);
            if (!await buyer.Inventory!.AddItemAsync(freeSlot, item).ConfigureAwait(false))
            {
                buyer.Logger.LogError("Couldn't move the bought {item} to the free slot {slot} of the inventory of {buyer}.", item, freeSlot, buyer);
                return false;
            }

            seller.PersistenceContext.Detach(item);
            foreach (var (paymentItem, _) in purchase.PaymentItems)
            {
                buyer.PersistenceContext.Detach(paymentItem);
            }

            if (await purchase.TradeContext.SaveChangesAsync().ConfigureAwait(false))
            {
                return true;
            }

            buyer.Logger.LogError("The purchase of {item} by {buyer} from {seller} couldn't be saved.", item, buyer, seller);
        }
        catch (Exception ex)
        {
            buyer.Logger.LogError(ex, "The purchase of {item} by {buyer} from {seller} couldn't be saved.", item, buyer, seller);
        }

        return false;
    }

    /// <summary>
    /// Gives the item back to the seller and the price back to the buyer.
    /// </summary>
    /// <param name="purchase">The purchase.</param>
    /// <param name="exchange">The exchange which handled the payment.</param>
    /// <param name="item">The item which couldn't be sold.</param>
    /// <param name="slot">The slot of the item in the store.</param>
    private async ValueTask UndoAsync(ShopPurchase purchase, IShopCurrencyExchange exchange, Item item, byte slot)
    {
        var (buyer, seller) = (purchase.Buyer, purchase.Seller);

        // The previous owners track the items again before they get them back. So the way back is a change which their
        // next save writes. It matters when the purchase was saved, and only the answer of the database got lost.
        this.TakeOver(seller, item);
        foreach (var (paymentItem, _) in purchase.PaymentItems)
        {
            this.TakeOver(buyer, paymentItem);
        }

        if (buyer.Inventory!.GetItem(item.ItemSlot) == item)
        {
            await buyer.Inventory.RemoveItemAsync(item).ConfigureAwait(false);
        }

        item.SetStorePrice(purchase.Price);
        if (!await seller.ShopStorage!.PutBackAsync(slot, item).ConfigureAwait(false))
        {
            // Shouldn't happen, because the slot was free.
            seller.Logger.LogCritical("Couldn't put {item} back to the slot {slot} of the store of {seller} after a failed purchase.", item, slot, seller);
        }

        await exchange.UndoPaymentAsync(purchase).ConfigureAwait(false);
        await this.TrySaveAsync(seller).ConfigureAwait(false);
        await this.TrySaveAsync(buyer).ConfigureAwait(false);
    }

    /// <summary>
    /// Lets the persistence context of the owner of an item track it, starting with its current values.
    /// </summary>
    /// <param name="owner">The owner.</param>
    /// <param name="item">The item, which exists in the database.</param>
    private void TakeOver(Player owner, Item item)
    {
        try
        {
            // Without the parent, because the inventory and the other items of the owner are tracked already,
            // and they may contain changes which aren't saved yet.
            owner.PersistenceContext.Detach(item);
            owner.PersistenceContext.AttachWithoutParent(item);
        }
        catch (Exception ex)
        {
            owner.Logger.LogError(ex, "Couldn't attach {item} to the persistence context of its owner {owner}.", item, owner);
        }
    }

    private async ValueTask<bool> TrySaveAsync(Player player)
    {
        try
        {
            if (await player.SaveProgressAsync().ConfigureAwait(false))
            {
                return true;
            }

            player.Logger.LogError("The progress of {player} couldn't be saved for a purchase in a personal store.", player);
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "The progress of {player} couldn't be saved for a purchase in a personal store.", player);
        }

        return false;
    }

    private async ValueTask ShowPurchaseFailedAsync(Player player, Player seller, ItemBuyResult result)
    {
        await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(seller, result, null)).ConfigureAwait(false);
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PlayerShopPurchaseFailed)).ConfigureAwait(false);
    }

    private async ValueTask ShowPaymentFailedAsync(Player player, Player seller, ShopPrice price, ShopPaymentResult paymentResult)
    {
        var isZen = price.Kind == ShopPriceKind.Zen;
        switch (paymentResult)
        {
            case ShopPaymentResult.LackOfCurrency when isZen:
                await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(seller, ItemBuyResult.LackOfMoney, null)).ConfigureAwait(false);
                break;
            case ShopPaymentResult.LackOfCurrency:
                // The client shows a message about zen for the result, so we tell the actual price.
                await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(seller, ItemBuyResult.LackOfPriceCurrency, null)).ConfigureAwait(false);
                await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PlayerShopNotEnoughCurrency), price.Amount, player.GetCurrencyName(price)).ConfigureAwait(false);
                break;
            case ShopPaymentResult.ExactAmountNotPayable:
                await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(seller, ItemBuyResult.LackOfPriceCurrency, null)).ConfigureAwait(false);
                await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PlayerShopItemPriceNotPayableExactly), price.Amount, player.GetCurrencyName(price)).ConfigureAwait(false);
                break;
            case ShopPaymentResult.SellerOverflow:
            case ShopPaymentResult.SellerInventoryFull:
                await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(seller, ItemBuyResult.MoneyOverflowOrNotEnoughSpace, null)).ConfigureAwait(false);
                await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.SellerInventoryFull)).ConfigureAwait(false);
                break;
            default:
                await player.InvokeViewPlugInAsync<IPlayerShopBuyRequestResultPlugIn>(p => p.ShowResultAsync(seller, ItemBuyResult.Undefined, null)).ConfigureAwait(false);
                break;
        }
    }
}