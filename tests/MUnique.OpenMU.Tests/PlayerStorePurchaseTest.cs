// <copyright file="PlayerStorePurchaseTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Threading;
using Moq;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.PlayerStore;
using MUnique.OpenMU.GameLogic.PlayerShopCurrencies;
using MUnique.OpenMU.GameLogic.Views.Inventory;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests that a purchase in a personal store either happens completely or not at all, and that it never blocks the players.
/// The same with a real database is tested by the <see cref="PlayerStorePostgreSqlTest"/>.
/// </summary>
[TestFixture]
public class PlayerStorePurchaseTest
{
    private const byte StoreSlot = 204;
    private const byte JewelSlot = 20;
    private const int StartMoney = 1000;
    private const int StartCoins = 500;
    private const int Price = 300;

    /// <summary>
    /// More than the time which a purchase waits for the players.
    /// </summary>
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(20);

    private readonly ItemDefinition _jewel = new Persistence.BasicModel.ItemDefinition { Number = 13, Group = 14, Width = 1, Height = 1, Durability = 1 };
    private readonly ItemDefinition _soldItemDefinition = new Persistence.BasicModel.ItemDefinition { Number = 1, Group = 0, Width = 1, Height = 2, Durability = 20 };

    private PlayerStoreFaultContextProvider _faults = null!;
    private IGameContext _game = null!;

    /// <summary>
    /// Creates the game.
    /// </summary>
    [SetUp]
    public void CreateGame()
    {
        this._faults = new PlayerStoreFaultContextProvider(new InMemoryPersistenceContextProvider());
        this._game = GameContextTestHelper.CreateGameContext(
            [new PlugInConfiguration { TypeId = typeof(PlayerShopCurrenciesFeaturePlugIn).GUID, IsActive = false }],
            contextProvider: this._faults);
        var configuration = new PlayerShopCurrenciesConfiguration { IsWCoinCAllowed = true };
        configuration.PriceItems.Add(this._jewel);
        this._game.FeaturePlugIns.AddPlugIn(new PlayerShopCurrenciesFeaturePlugIn { Configuration = configuration }, true);
        this._game.Configuration.Items.Add(this._jewel);
    }

    /// <summary>
    /// When the items can't be saved, the seller keeps the item, the buyer keeps the price, and the store stays open.
    /// </summary>
    /// <param name="kind">The kind of the price.</param>
    /// <param name="fault">The kind of failure.</param>
    [Test]
    public async Task ItemAndPriceAreGivenBackWhenSaveFailsAsync(
        [Values] ShopPriceKind kind,
        [Values((int)TradeSaveFault.ThrowsBeforeSaving, (int)TradeSaveFault.ReturnsFalse)] int fault)
    {
        var (seller, buyer) = await this.CreatePlayersAsync().ConfigureAwait(false);
        var item = await this.AddStoreItemAsync(seller, kind).ConfigureAwait(false);
        var jewels = await this.AddJewelsAsync(buyer).ConfigureAwait(false);
        this._faults.Fault = (TradeSaveFault)fault;

        await BuyAsync(buyer, seller).ConfigureAwait(false);

        VerifyResult(buyer, seller, ItemBuyResult.Undefined, null);
        this.AssertNothingChanged(seller, buyer, item, kind, jewels);
        Mock.Get(seller.ViewPlugIns.GetPlugIn<IItemRemovedPlugIn>()!).Verify(view => view.RemoveItemAsync(It.IsAny<byte>()), Times.Never);
        Mock.Get(buyer.ViewPlugIns.GetPlugIn<IItemRemovedPlugIn>()!).Verify(view => view.RemoveItemAsync(It.IsAny<byte>()), Times.Never);

        this._faults.Fault = TradeSaveFault.None;
        await BuyAsync(buyer, seller).ConfigureAwait(false);

        VerifyResult(buyer, seller, ItemBuyResult.Success, item);
        Assert.That(buyer.Inventory!.Items, Does.Contain(item));
        Assert.That(seller.ShopStorage!.Items, Is.Empty);
    }

    /// <summary>
    /// When one of the players can't be saved, the purchase is cancelled before the items are touched.
    /// </summary>
    /// <param name="kind">The kind of the price.</param>
    /// <param name="isSeller">If set to <c>true</c>, the seller can't be saved; otherwise, the buyer.</param>
    [Test]
    public async Task PurchaseIsCancelledWhenPlayerCantBeSavedAsync([Values] ShopPriceKind kind, [Values] bool isSeller)
    {
        var (seller, buyer) = await this.CreatePlayersAsync().ConfigureAwait(false);
        var item = await this.AddStoreItemAsync(seller, kind).ConfigureAwait(false);
        var jewels = await this.AddJewelsAsync(buyer).ConfigureAwait(false);
        var isPurchaseSaved = false;
        this._faults.UnsaveablePlayers.Add((isSeller ? seller : buyer).PersistenceContext);
        this._faults.BeforeSave = () =>
        {
            isPurchaseSaved = true;
            return Task.CompletedTask;
        };

        await BuyAsync(buyer, seller).ConfigureAwait(false);

        VerifyResult(buyer, seller, ItemBuyResult.Undefined, null);
        this.AssertNothingChanged(seller, buyer, item, kind, jewels);
        Assert.That(isPurchaseSaved, Is.False);
    }

    /// <summary>
    /// When the seller leaves the world while the purchase waits for the database, nothing is sold.
    /// A player without a character can't receive zen, so it would be lost.
    /// </summary>
    [Test]
    public async Task NothingIsSoldWhenSellerLeavesMeanwhileAsync()
    {
        var (seller, buyer) = await this.CreatePlayersAsync().ConfigureAwait(false);
        var item = await this.AddStoreItemAsync(seller, ShopPriceKind.Zen).ConfigureAwait(false);
        var (sellerMoney, buyerMoney) = (seller.Money, buyer.Money);
        var sellerInventory = seller.SelectedCharacter!.Inventory!;
        this._faults.BeforePlayerSave = () => seller.SetSelectedCharacterAsync(null).AsTask().GetAwaiter().GetResult();

        await BuyAsync(buyer, seller).ConfigureAwait(false);

        this._faults.BeforePlayerSave = null;
        VerifyResult(buyer, seller, ItemBuyResult.NotAvailable, null);
        Assert.That(buyer.Money, Is.EqualTo(buyerMoney));
        Assert.That(sellerInventory.Money, Is.EqualTo(sellerMoney));
        Assert.That(buyer.Inventory!.Items, Does.Not.Contain(item));
        Assert.That(seller.ShopStorage!.Items, Does.Contain(item));
    }

    /// <summary>
    /// Two players buy from each other at the same time, while each of them handles a packet.
    /// Each of them would wait for the other one forever without a common order of the locks.
    /// </summary>
    [Test]
    public async Task PlayersCanBuyFromEachOtherAtTheSameTimeAsync()
    {
        var (first, second) = await this.CreatePlayersAsync().ConfigureAwait(false);
        for (var round = 0; round < 50; round++)
        {
            var firstItem = await this.AddStoreItemAsync(first, ShopPriceKind.Zen).ConfigureAwait(false);
            var secondItem = await this.AddStoreItemAsync(second, ShopPriceKind.Zen).ConfigureAwait(false);
            using var bothHandlePacket = new Barrier(2);
            await Task.WhenAll(
                Task.Run(() => HandlePacketAsync(first, second)),
                Task.Run(() => HandlePacketAsync(second, first))).WaitAsync(TestTimeout).ConfigureAwait(false);

            VerifyResult(first, second, ItemBuyResult.Success, secondItem);
            VerifyResult(second, first, ItemBuyResult.Success, firstItem);
            Assert.That(first.Inventory!.Items.Single(), Is.SameAs(secondItem));
            Assert.That(second.Inventory!.Items.Single(), Is.SameAs(firstItem));
            Assert.That((first.Money, second.Money), Is.EqualTo((StartMoney, StartMoney)));
            await first.Inventory.RemoveItemAsync(secondItem).ConfigureAwait(false);
            await second.Inventory.RemoveItemAsync(firstItem).ConfigureAwait(false);

            async Task HandlePacketAsync(Player buyer, Player seller)
                => await buyer.RunPersistenceExclusiveAsync(async () =>
                {
                    bothHandlePacket.SignalAndWait();
                    await new BuyRequestAction().BuyItemAsync(buyer, seller, StoreSlot).ConfigureAwait(false);
                }).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The seller handles a packet which saves the buyer, like the accept of a trade does, while the buyer buys from the seller.
    /// Whatever is first, no one waits forever.
    /// </summary>
    [Test]
    public async Task PurchaseDoesntBlockPlayerWhoSavesTheBuyerAsync()
    {
        // In both orders of creation, because the order of the locks depends on it.
        var (first, second) = await this.CreatePlayersAsync().ConfigureAwait(false);
        foreach (var (seller, buyer) in new[] { (first, second), (second, first) })
        {
            var item = await this.AddStoreItemAsync(seller, ShopPriceKind.Zen).ConfigureAwait(false);
            using var bothHandlePacket = new Barrier(2);
            var purchase = Task.Run(async () => await buyer.RunPersistenceExclusiveAsync(async () =>
            {
                bothHandlePacket.SignalAndWait();
                await new BuyRequestAction().BuyItemAsync(buyer, seller, StoreSlot).ConfigureAwait(false);
            }).ConfigureAwait(false));
            var trade = Task.Run(async () => await seller.RunPersistenceExclusiveAsync(async () =>
            {
                bothHandlePacket.SignalAndWait();
                await Task.Delay(100).ConfigureAwait(false);
                await buyer.SaveProgressAsync().ConfigureAwait(false);
            }).ConfigureAwait(false));

            await Task.WhenAll(purchase, trade).WaitAsync(TestTimeout).ConfigureAwait(false);

            // It's sold, or cancelled completely, when both waited for each other.
            var isSold = buyer.Inventory!.Items.Contains(item);
            Assert.That(seller.ShopStorage!.Items.Contains(item), Is.EqualTo(!isSold));
            VerifyResult(buyer, seller, isSold ? ItemBuyResult.Success : ItemBuyResult.InTransaction, isSold ? item : null);
        }
    }

    /// <summary>
    /// Only one of two buyers gets the item, and only that one pays.
    /// </summary>
    [Test]
    public async Task ItemIsSoldOnlyOnceAsync()
    {
        var (seller, firstBuyer) = await this.CreatePlayersAsync().ConfigureAwait(false);
        var secondBuyer = await this.CreatePlayerAsync().ConfigureAwait(false);
        var item = await this.AddStoreItemAsync(seller, ShopPriceKind.Zen).ConfigureAwait(false);

        await Task.WhenAll(
            Task.Run(() => BuyAsync(firstBuyer, seller)),
            Task.Run(() => BuyAsync(secondBuyer, seller))).WaitAsync(TestTimeout).ConfigureAwait(false);

        Assert.That(new[] { firstBuyer, secondBuyer }.Count(buyer => buyer.Inventory!.Items.Contains(item)), Is.EqualTo(1));
        Assert.That(firstBuyer.Money + secondBuyer.Money, Is.EqualTo((2 * StartMoney) - Price));
        Assert.That(seller.Money, Is.EqualTo(StartMoney + Price));
    }

    /// <summary>
    /// A player who is trading or crafting has a backup of the inventory. When that's cancelled, the backup would bring back
    /// the sold item or the paid price, so the purchase is refused.
    /// </summary>
    /// <param name="isSeller">If set to <c>true</c>, the seller is trading; otherwise, the buyer.</param>
    [Test]
    public async Task PlayerWithInventoryBackupCantBuyOrSellAsync([Values] bool isSeller)
    {
        var (seller, buyer) = await this.CreatePlayersAsync().ConfigureAwait(false);
        var item = await this.AddStoreItemAsync(seller, ShopPriceKind.Zen).ConfigureAwait(false);
        var trader = isSeller ? seller : buyer;
        trader.BackupInventory = new BackupItemStorage(trader.Inventory!.ItemStorage);

        await BuyAsync(buyer, seller).ConfigureAwait(false);

        VerifyResult(buyer, seller, ItemBuyResult.InTransaction, null);
        this.AssertNothingChanged(seller, buyer, item, ShopPriceKind.Zen, []);

        trader.BackupInventory = null;
        await BuyAsync(buyer, seller).ConfigureAwait(false);
        VerifyResult(buyer, seller, ItemBuyResult.Success, item);
    }

    /// <summary>
    /// Nobody can buy from the own store.
    /// </summary>
    [Test]
    public async Task OwnItemCantBeBoughtAsync()
    {
        var (seller, _) = await this.CreatePlayersAsync().ConfigureAwait(false);
        var item = await this.AddStoreItemAsync(seller, ShopPriceKind.Zen).ConfigureAwait(false);

        await BuyAsync(seller, seller).WaitAsync(TestTimeout).ConfigureAwait(false);

        VerifyResult(seller, seller, ItemBuyResult.ItemBlock, null);
        this.AssertNothingChanged(seller, seller, item, ShopPriceKind.Zen, []);
    }

    private static async Task BuyAsync(Player buyer, Player seller)
        => await buyer.RunPersistenceExclusiveAsync(() => new BuyRequestAction().BuyItemAsync(buyer, seller, StoreSlot)).ConfigureAwait(false);

    private static void VerifyResult(Player buyer, Player seller, ItemBuyResult result, Item? item)
        => Mock.Get(buyer.ViewPlugIns.GetPlugIn<IPlayerShopBuyRequestResultPlugIn>()!).Verify(view => view.ShowResultAsync(seller, result, item), Times.Once);

    private void AssertNothingChanged(Player seller, Player buyer, Item item, ShopPriceKind kind, IReadOnlyList<Item> jewels)
    {
        Assert.Multiple(() =>
        {
            Assert.That(seller.ShopStorage!.StoreOpen, Is.True);
            Assert.That(seller.ShopStorage.GetItem(StoreSlot), Is.SameAs(item));
            Assert.That(item.ItemSlot, Is.EqualTo(StoreSlot));
            Assert.That(item.GetStorePrice(), Is.EqualTo(this.CreatePrice(kind)));
            Assert.That(buyer.Inventory!.Items, Is.EquivalentTo(jewels));
            Assert.That(jewels.Select(jewel => jewel.ItemSlot), Is.EqualTo(Enumerable.Range(JewelSlot, jewels.Count)));
            Assert.That((seller.Money, buyer.Money), Is.EqualTo((StartMoney, StartMoney)));
            Assert.That((seller.Account!.WCoinC, buyer.Account!.WCoinC), Is.EqualTo((StartCoins, StartCoins)));
        });
    }

    private ShopPrice CreatePrice(ShopPriceKind kind) => kind switch
    {
        ShopPriceKind.Item => new ShopPrice(3, this._jewel),
        ShopPriceKind.AccountCoin => new ShopPrice(Price, CoinType: CashShopCoinType.WCoinC),
        _ => new ShopPrice(Price),
    };

    private async Task<(Player Seller, Player Buyer)> CreatePlayersAsync()
        => (await this.CreatePlayerAsync().ConfigureAwait(false), await this.CreatePlayerAsync().ConfigureAwait(false));

    private async Task<Player> CreatePlayerAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(this._game).ConfigureAwait(false);
        player.Money = StartMoney;
        player.Account!.WCoinC = StartCoins;
        return player;
    }

    private async Task<Item> AddStoreItemAsync(Player seller, ShopPriceKind kind)
    {
        var item = new Persistence.BasicModel.Item { Id = Guid.NewGuid(), Definition = this._soldItemDefinition, Durability = 20 };
        item.SetStorePrice(this.CreatePrice(kind));
        seller.ShopStorage!.StoreOpen = false;
        Assert.That(await seller.ShopStorage.AddItemAsync(StoreSlot, item).ConfigureAwait(false), Is.True);
        seller.ShopStorage.StoreOpen = true;
        return item;
    }

    private async Task<IReadOnlyList<Item>> AddJewelsAsync(Player player)
    {
        var jewels = new List<Item>();
        for (var i = 0; i < 3; i++)
        {
            var jewel = new Persistence.BasicModel.Item { Id = Guid.NewGuid(), Definition = this._jewel, Durability = 1 };
            Assert.That(await player.Inventory!.AddItemAsync((byte)(JewelSlot + i), jewel).ConfigureAwait(false), Is.True);
            jewels.Add(jewel);
        }

        return jewels;
    }
}
