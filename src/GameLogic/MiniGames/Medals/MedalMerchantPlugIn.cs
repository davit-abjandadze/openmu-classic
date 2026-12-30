// <copyright file="MedalMerchantPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.MiniGames.Medals;

using System.Runtime.InteropServices;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Administration;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Views.Inventory;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A merchant NPC which sells items for silver medals instead of zen, by default
/// Thompson the Merchant with the Boxes of Kundun +4 and +5.
/// The merchant offers the items of the configuration instead of the items of its merchant store,
/// so items can be added, changed and removed in the configuration while the server is running.
/// The silver medal items in the inventory, e.g. dropped by bosses, can pay as well; they're only removed when the purchase succeeds.
/// The Exchange window of the client sells the same items for the same prices, without going to the merchant.
/// </summary>
[Guid("3E9D4B27-6C1A-4D85-B0F3-8A2E5C7D1B12")]
[PlugIn]
[Display(Name = "Medal merchant", Description = "A merchant NPC which sells the configured items for silver medals instead of zen, by default Thompson the Merchant with the Boxes of Kundun. Items can be added to the configuration while the server is running.")]
public class MedalMerchantPlugIn : INpcItemPurchasePlugIn, IMerchantStoreItemsPlugIn, ISupportCustomConfiguration<MedalMerchantConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    private static readonly int StoreColumns = InventoryConstants.RowSize;

    private static readonly int StoreRows = InventoryConstants.WarehouseRows;

    private Store? _store;

    /// <inheritdoc />
    public MedalMerchantConfiguration? Configuration { get; set; }

    /// <summary>
    /// Finds the active plugin of the game.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <returns>The plugin, or <c>null</c> if it isn't active.</returns>
    public static MedalMerchantPlugIn? GetActive(IGameContext gameContext)
        => gameContext.PlugInManager.GetActivePlugInsOf<INpcItemPurchasePlugIn>().OfType<MedalMerchantPlugIn>().FirstOrDefault();

    /// <summary>
    /// Counts the silver medals with which the player can pay: the ones in the inventory and the credited ones.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The number of silver medals.</returns>
    public static int CountSilverMedals(Player player)
        => (int)(player.Attributes?[MedalStats.SilverMedals] ?? 0) + MedalItems.CountSilver(player);

    /// <inheritdoc />
    public object CreateDefaultConfig() => MedalMerchantConfiguration.CreateDefault();

    /// <inheritdoc />
    public void ProvideStoreItems(Player player, NonPlayerCharacter merchant, MerchantStoreItemsArgs eventArgs)
    {
        if (merchant.Definition.Number == this.Configuration?.MerchantNumber
            && this.GetStore(player) is { } store)
        {
            eventArgs.Items = store.Items;
        }
    }

    /// <summary>
    /// Gets the items which are sold for silver medals, in the order of the configuration, for the Exchange window.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The offers, or <c>null</c> if the plugin has no configuration.</returns>
    public MedalOffers? GetOffers(Player player)
        => this.GetStore(player) is { } store
            ? new MedalOffers(store.Id, store.Items.Select(item => new MedalOffer(item, store.Prices[item].SilverMedals)).ToList())
            : null;

    /// <summary>
    /// Buys one of the offers of <see cref="GetOffers"/> for silver medals. Nothing changes, if that isn't possible.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="offersId">The <see cref="MedalOffers.Id"/> of the offers which the player saw. Changed offers are refused.</param>
    /// <param name="offerIndex">The index of the offer.</param>
    /// <returns><c>true</c>, if the player got the item and paid for it.</returns>
    public ValueTask<bool> BuyOfferAsync(Player player, Guid offersId, int offerIndex)
        => player.RunPersistenceExclusiveAsync(async () =>
        {
            if (this.GetStore(player) is not { } store
                || store.Id != offersId
                || offerIndex < 0
                || offerIndex >= store.Items.Count
                || store.Items[offerIndex] is not { Definition.IsActive: true } offeredItem
                || player.Inventory is not { } inventory
                || player.BackupInventory is not null
                || player.DuelRoom is { RestrictAssistance: true })
            {
                return false;
            }

            var price = store.Prices[offeredItem];
            if (!await CheckSilverMedalsAsync(player, price).ConfigureAwait(false))
            {
                return false;
            }

            var item = player.PersistenceContext.CreateNew<Item>();
            item.AssignValues(offeredItem);
            if (!await inventory.AddItemAsync(item).ConfigureAwait(false))
            {
                await player.PersistenceContext.DeleteAsync(item).ConfigureAwait(false);
                await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.InventoryFull)).ConfigureAwait(false);
                return false;
            }

            await player.InvokeViewPlugInAsync<IItemAppearPlugIn>(p => p.ItemAppearAsync(item)).ConfigureAwait(false);
            if (await PayAsync(player, price).ConfigureAwait(false))
            {
                return true;
            }

            player.Logger.LogError("Failed to persist the purchase for silver medals of {Player}.", player);
            await player.DisconnectAsync().ConfigureAwait(false);
            return false;
        });

    /// <inheritdoc />
    public async ValueTask BeforePurchaseAsync(Player player, NonPlayerCharacter merchant, NpcItemPurchaseArgs eventArgs)
    {
        if (this.Configuration is not { } configuration
            || merchant.Definition.Number != configuration.MerchantNumber)
        {
            return;
        }

        if (this.GetPrice(configuration, eventArgs.StoreItem) is not { } price || player.Attributes is null)
        {
            eventArgs.Cancel = true;
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemUnknown)).ConfigureAwait(false);
            return;
        }

        // The medals are paid after the item was added to the inventory, see AfterPurchaseAsync.
        // Until then, the medal items stay in the inventory.
        if (!await CheckSilverMedalsAsync(player, price).ConfigureAwait(false))
        {
            eventArgs.Cancel = true;
            return;
        }

        eventArgs.Price = 0;
    }

    /// <inheritdoc />
    public async ValueTask AfterPurchaseAsync(Player player, NonPlayerCharacter merchant, NpcItemPurchaseArgs eventArgs, Item boughtItem)
    {
        if (this.Configuration is not { } configuration
            || merchant.Definition.Number != configuration.MerchantNumber
            || this.GetPrice(configuration, eventArgs.StoreItem) is not { } price)
        {
            return;
        }

        await PayAsync(player, price).ConfigureAwait(false);
    }

    /// <summary>
    /// Checks whether the player has enough silver medals for the price, and tells the player if not.
    /// </summary>
    private static async ValueTask<bool> CheckSilverMedalsAsync(Player player, MedalMerchantConfiguration.MedalPrice price)
    {
        var silverMedals = CountSilverMedals(player);
        if (silverMedals >= price.SilverMedals)
        {
            return true;
        }

        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.MedalMerchantNotEnough), GetName(player, price), price.SilverMedals, silverMedals).ConfigureAwait(false);
        return false;
    }

    /// <summary>
    /// Pays for an item which is already in the inventory, and saves the progress.
    /// The deposited medals are paid first, then the medal items of the inventory.
    /// </summary>
    /// <returns><c>true</c>, if the progress was saved.</returns>
    private static async ValueTask<bool> PayAsync(Player player, MedalMerchantConfiguration.MedalPrice price)
    {
        if (player.Attributes is not { } attributes)
        {
            return false;
        }

        var fromDeposit = Math.Min((int)attributes[MedalStats.SilverMedals], price.SilverMedals);
        await MedalItems.TryRemoveSilverAsync(player, price.SilverMedals - fromDeposit, () => attributes[MedalStats.SilverMedals] -= fromDeposit).ConfigureAwait(false);
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.MedalMerchantBought), GetName(player, price), price.SilverMedals, CountSilverMedals(player)).ConfigureAwait(false);
        return await player.SaveProgressAsync().ConfigureAwait(false);
    }

    private static string GetName(Player player, MedalMerchantConfiguration.MedalPrice price)
        => RewardItems.GetName(player, price.Name, price.ItemGroup, price.ItemNumber, price.ItemLevel);

    /// <summary>
    /// Creates the items of the store of the configuration. An item is put into the first free slot
    /// where it fits, row by row. Items which don't fit or whose options aren't allowed by their definition are left out.
    /// </summary>
    private static Store CreateStore(MedalMerchantConfiguration configuration, GameConfiguration gameConfiguration)
    {
        var occupied = new bool[StoreRows, StoreColumns];
        var items = new List<Item>();
        var prices = new Dictionary<Item, MedalMerchantConfiguration.MedalPrice>(ReferenceEqualityComparer.Instance);
        foreach (var price in configuration.Prices)
        {
            var specification = new ItemSpecification(price.ItemGroup, price.ItemNumber, price.ItemLevel, price.Skill, price.Luck, price.OptionLevel, price.ExcellentOptions);
            if (gameConfiguration.Items.FirstOrDefault(i => i.Group == price.ItemGroup && i.Number == price.ItemNumber) is not { } definition
                || !GameMasterItemFactory.IsValid(definition, specification)
                || FindFreeSlot(occupied, definition.Width, definition.Height) is not { } slot)
            {
                continue;
            }

            var item = GameMasterItemFactory.CreateItem(definition, specification);
            if (item.IsWearable())
            {
                item.Durability = item.GetMaximumDurabilityOfOnePiece();
            }

            item.ItemSlot = slot;
            items.Add(item);
            prices.Add(item, price);
        }

        return new Store(Guid.NewGuid(), configuration, gameConfiguration, items, prices);
    }

    private static byte? FindFreeSlot(bool[,] occupied, byte width, byte height)
    {
        width = Math.Max((byte)1, width);
        height = Math.Max((byte)1, height);
        for (var row = 0; row <= StoreRows - height; row++)
        {
            for (var column = 0; column <= StoreColumns - width; column++)
            {
                if (!IsFree(occupied, row, column, width, height))
                {
                    continue;
                }

                for (var r = row; r < row + height; r++)
                {
                    for (var c = column; c < column + width; c++)
                    {
                        occupied[r, c] = true;
                    }
                }

                return (byte)((row * StoreColumns) + column);
            }
        }

        return null;
    }

    private static bool IsFree(bool[,] occupied, int row, int column, int width, int height)
    {
        for (var r = row; r < row + height; r++)
        {
            for (var c = column; c < column + width; c++)
            {
                if (occupied[r, c])
                {
                    return false;
                }
            }
        }

        return true;
    }

    private Store? GetStore(Player player)
    {
        if (this.Configuration is not { } configuration)
        {
            return null;
        }

        // A changed configuration is a new instance, so the store is created again after a change.
        var gameConfiguration = player.GameContext.Configuration;
        var store = this._store;
        if (store is null || store.Configuration != configuration || store.GameConfiguration != gameConfiguration)
        {
            store = CreateStore(configuration, gameConfiguration);
            this._store = store;
        }

        return store;
    }

    private MedalMerchantConfiguration.MedalPrice? GetPrice(MedalMerchantConfiguration configuration, Item storeItem)
        => this._store is { } store && store.Prices.TryGetValue(storeItem, out var price)
            ? price
            : configuration.GetPrice(storeItem);

    /// <summary>
    /// The items of the store which were created for a configuration, with their prices.
    /// </summary>
    private sealed record Store(
        Guid Id,
        MedalMerchantConfiguration Configuration,
        GameConfiguration GameConfiguration,
        List<Item> Items,
        Dictionary<Item, MedalMerchantConfiguration.MedalPrice> Prices);
}
