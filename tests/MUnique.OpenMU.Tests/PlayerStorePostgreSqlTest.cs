// <copyright file="PlayerStorePostgreSqlTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Diagnostics;
using System.Threading;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.GameLogic.PlayerActions.PlayerStore;
using MUnique.OpenMU.GameLogic.PlayerShopCurrencies;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Views.Inventory;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.EntityFramework;
using MUnique.OpenMU.Persistence.EntityFramework.Json;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests the purchase in a personal store with real accounts in a PostgreSQL database: after it, both players can still
/// save their progress, and the database contains what the players have.
/// Set <c>OPENMU_TEST_POSTGRES</c> to the connection string of a disposable PostgreSQL server, with a user which
/// may create databases, to run it. It creates a database with a unique name and drops it afterwards.
/// </summary>
[TestFixture]
[NonParallelizable]
public class PlayerStorePostgreSqlTest
{
    private const byte JewelSlot = 40;
    private const int StartMoney = 1_000_000;
    private const int StartCoins = 500;
    private const int Price = 300;

    private static readonly byte StoreSlot = InventoryConstants.FirstStoreItemSlotIndex;

    private static int _lastAccount;

    private readonly string _databaseName = "openmu_player_store_" + Guid.NewGuid().ToString("N");
    private readonly List<Player> _players = [];
    private IDisposable? _connectionSettings;
    private PersistenceContextProvider _contextProvider = null!;
    private PlayerStoreFaultContextProvider _faults = null!;
    private GameConfiguration _configuration = null!;
    private GameContext _game = null!;

    /// <summary>
    /// The currency of a price.
    /// </summary>
    public enum Currency
    {
        /// <summary>The price is in zen.</summary>
        Zen,

        /// <summary>The price is in jewels.</summary>
        Jewel,

        /// <summary>The price is in coins of the account.</summary>
        Coin,
    }

    /// <summary>
    /// Creates the database with all migrations and the data of version 0.75.
    /// </summary>
    [OneTimeSetUp]
    public async Task CreateDatabaseAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable("OPENMU_TEST_POSTGRES");
        if (string.IsNullOrEmpty(connectionString))
        {
            Assert.Ignore("Set OPENMU_TEST_POSTGRES to run the PostgreSQL tests of the personal store.");
        }

        // The migrations read the role names from 'User Id=...;' and their passwords from 'Password=...;'.
        var server = new NpgsqlConnectionStringBuilder(connectionString);
        var databaseConnection = $"Server={server.Host};Port={server.Port};User Id={server.Username};Password={server.Password};Database={this._databaseName};Command Timeout=120;";
        this._connectionSettings = ConnectionConfigurator.UseTemporarily(new OneDatabaseSettingProvider(databaseConnection));

        // The host registers them as well; the configuration loader needs them.
        if (!JsonConverterRegistry.Converters.OfType<LocalizedStringJsonConverter>().Any())
        {
            JsonConverterRegistry.RegisterConverter(new LocalizedStringJsonConverter());
        }

        if (!JsonConverterRegistry.Converters.OfType<BinaryAsHexJsonConverter>().Any())
        {
            JsonConverterRegistry.RegisterConverter(new BinaryAsHexJsonConverter());
        }

        this._contextProvider = new PersistenceContextProvider(NullLoggerFactory.Instance, null);
        await this._contextProvider.ApplyAllPendingUpdatesAsync().ConfigureAwait(false);
        await new Persistence.Initialization.Version075.DataInitialization(this._contextProvider, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);

        this._contextProvider.ResetCache();
        this._faults = new PlayerStoreFaultContextProvider(this._contextProvider);
        using var context = this._contextProvider.CreateNewConfigurationContext();
        this._configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).Single();
        this._game = this.CreateGame();
    }

    /// <summary>
    /// Drops the database and brings back the previous connection settings.
    /// </summary>
    [OneTimeTearDown]
    public async Task DropDatabaseAsync()
    {
        if (this._connectionSettings is null)
        {
            return;
        }

        try
        {
            if (this._game is not null)
            {
                await this._game.DisposeAsync().ConfigureAwait(false);
            }

            NpgsqlConnection.ClearAllPools();
            await using var context = new EntityDataContext();
            await context.Database.EnsureDeletedAsync().ConfigureAwait(false);
        }
        finally
        {
            this._connectionSettings.Dispose();
        }
    }

    /// <summary>
    /// Disposes the players of the test.
    /// </summary>
    [TearDown]
    public async Task DisposePlayersAsync()
    {
        if (this._faults is not null)
        {
            this._faults.Fault = TradeSaveFault.None;
            this._faults.BeforeSave = null;
            this._faults.UnsaveablePlayers.Clear();
        }

        foreach (var player in this._players)
        {
            await player.DisposeAsync().ConfigureAwait(false);
        }

        this._players.Clear();
    }

    /// <summary>
    /// The seller got the item a moment ago, so it was never saved. After the purchase, both players
    /// can save their progress, and it's all there when they log in again.
    /// </summary>
    /// <param name="currency">The currency of the price.</param>
    /// <param name="hasOption">If set to <c>true</c>, the item has an option, which is a row of its own.</param>
    [Test]
    public async Task UnsavedItemIsBoughtAndSavedAsync([Values] Currency currency, [Values] bool hasOption)
    {
        var (seller, buyer) = await this.EnterWorldAsync().ConfigureAwait(false);
        var item = await this.AddStoreItemAsync(seller, currency, hasOption).ConfigureAwait(false);
        var jewels = currency == Currency.Jewel ? await this.AddJewelsAsync(buyer, 3).ConfigureAwait(false) : [];

        await BuyAsync(buyer, seller).ConfigureAwait(false);

        VerifyResult(buyer, seller, ItemBuyResult.Success, item);
        await this.AssertSoldAsync(seller, buyer, item, currency, hasOption, jewels).ConfigureAwait(false);
    }

    /// <summary>
    /// When the items can't be saved, the seller has the item in the store again, the buyer has the price again, and
    /// that's also in the database. Then the item can be bought with the next attempt.
    /// </summary>
    /// <param name="currency">The currency of the price.</param>
    /// <param name="fault">The kind of failure.</param>
    [Test]
    public async Task FailedPurchaseChangesNothingAsync(
        [Values] Currency currency,
        [Values((int)TradeSaveFault.ThrowsBeforeSaving, (int)TradeSaveFault.ReturnsFalse, (int)TradeSaveFault.ThrowsAfterSaving)] int fault)
    {
        var (seller, buyer) = await this.EnterWorldAsync().ConfigureAwait(false);
        var item = await this.AddStoreItemAsync(seller, currency, true).ConfigureAwait(false);
        var jewels = await this.AddJewelsAsync(buyer, 3).ConfigureAwait(false);
        this._faults.Fault = (TradeSaveFault)fault;

        await BuyAsync(buyer, seller).ConfigureAwait(false);

        VerifyResult(buyer, seller, ItemBuyResult.Undefined, null);
        await this.AssertNotSoldAsync(seller, buyer, item, currency, jewels).ConfigureAwait(false);

        this._faults.Fault = TradeSaveFault.None;
        await BuyAsync(buyer, seller).ConfigureAwait(false);

        VerifyResult(buyer, seller, ItemBuyResult.Success, item);
        if (currency != Currency.Jewel)
        {
            foreach (var jewel in jewels)
            {
                await buyer.Inventory!.RemoveItemAsync(jewel).ConfigureAwait(false);
                await buyer.PersistenceContext.DeleteAsync(jewel).ConfigureAwait(false);
            }

            jewels = [];
        }

        await this.AssertSoldAsync(seller, buyer, item, currency, true, jewels).ConfigureAwait(false);
    }

    /// <summary>
    /// When one of the players can't be saved, nothing is sold, and the other player can still save.
    /// </summary>
    /// <param name="isSeller">If set to <c>true</c>, the seller can't be saved; otherwise, the buyer.</param>
    [Test]
    public async Task NothingIsSoldWhenPlayerCantBeSavedAsync([Values] bool isSeller)
    {
        var (seller, buyer) = await this.EnterWorldAsync().ConfigureAwait(false);
        var item = await this.AddStoreItemAsync(seller, Currency.Jewel).ConfigureAwait(false);
        var jewels = await this.AddJewelsAsync(buyer, 3).ConfigureAwait(false);

        // The state which the old purchase left behind: an item which isn't in the database, but looks like it is.
        var (broken, healthy) = isSeller ? (seller, buyer) : (buyer, seller);
        var brokenItem = broken.PersistenceContext.CreateNew<Item>();
        broken.PersistenceContext.Detach(brokenItem);
        brokenItem.Definition = this.GetJewel();
        Assert.That(await broken.Inventory!.AddItemAsync(60, brokenItem).ConfigureAwait(false), Is.True);
        Assert.That(async () => await broken.SaveProgressAsync().ConfigureAwait(false), Throws.InstanceOf<PersistenceConflictException>());

        await BuyAsync(buyer, seller).ConfigureAwait(false);

        VerifyResult(buyer, seller, ItemBuyResult.Undefined, null);
        Assert.That(seller.ShopStorage!.GetItem(StoreSlot), Is.SameAs(item));
        Assert.That(jewels.All(jewel => buyer.Inventory!.Items.Contains(jewel)), Is.True);
        Assert.That(await healthy.SaveProgressAsync().ConfigureAwait(false), Is.True);
    }

    /// <summary>
    /// The new owner can go on with the bought item and the jewels of the price: later changes are
    /// saved, and the item can be sold again before anything else is saved.
    /// </summary>
    [Test]
    public async Task BoughtItemIsChangedAndSoldAgainAsync()
    {
        var (seller, buyer) = await this.EnterWorldAsync().ConfigureAwait(false);
        var nextBuyer = await this.CreatePlayerAsync().ConfigureAwait(false);
        var item = await this.AddStoreItemAsync(seller, Currency.Jewel, true).ConfigureAwait(false);
        var jewels = await this.AddJewelsAsync(buyer, 3).ConfigureAwait(false);
        await BuyAsync(buyer, seller).ConfigureAwait(false);

        // The seller gets something new, and pays the buyer with one of the received jewels.
        var newItem = await this.AddStoreItemAsync(buyer, Currency.Jewel, false, (byte)(StoreSlot + 4)).ConfigureAwait(false);
        newItem.SetStorePrice(new ShopPrice(1, this.GetJewel()));
        await BuyAsync(seller, buyer, (byte)(StoreSlot + 4)).ConfigureAwait(false);
        VerifyResult(seller, buyer, ItemBuyResult.Success, newItem);

        // The buyer changes the item and sells it for zen.
        await buyer.Inventory!.RemoveItemAsync(item).ConfigureAwait(false);
        item.Level = 9;
        item.SetStorePrice(new ShopPrice(Price));
        buyer.ShopStorage!.StoreOpen = false;
        Assert.That(await buyer.ShopStorage.AddItemAsync(StoreSlot, item).ConfigureAwait(false), Is.True);
        buyer.ShopStorage.StoreOpen = true;
        await BuyAsync(nextBuyer, buyer).ConfigureAwait(false);
        VerifyResult(nextBuyer, buyer, ItemBuyResult.Success, item);
        item.Durability = 5;

        foreach (var player in new[] { seller, buyer, nextBuyer })
        {
            Assert.That(await player.SaveProgressAsync().ConfigureAwait(false), Is.True);
        }

        var sellerItems = (await this.LoadAsync(seller).ConfigureAwait(false)).Characters.Single().Inventory!.Items;
        var buyerItems = (await this.LoadAsync(buyer).ConfigureAwait(false)).Characters.Single().Inventory!.Items;
        var nextItem = (await this.LoadAsync(nextBuyer).ConfigureAwait(false)).Characters.Single().Inventory!.Items.Single();
        Assert.Multiple(() =>
        {
            Assert.That(sellerItems, Has.Count.EqualTo(3));
            Assert.That(sellerItems.Select(i => i.GetId()), Has.One.EqualTo(newItem.GetId()));
            Assert.That(buyerItems, Has.Count.EqualTo(1));
            Assert.That(sellerItems.Concat(buyerItems).Select(i => i.GetId()), Is.EquivalentTo(jewels.Append(newItem).Select(i => i.GetId())));
            Assert.That(nextItem.GetId(), Is.EqualTo(item.GetId()));
            Assert.That(nextItem.Level, Is.EqualTo(9));
            Assert.That(nextItem.Durability, Is.EqualTo(5));
            Assert.That(nextItem.ItemOptions, Has.Count.EqualTo(1));
        });
    }

    /// <summary>
    /// Two players buy from each other at the same time, while each of them handles a packet. No one waits
    /// forever, and everyone gets the item of the other one.
    /// </summary>
    [Test]
    public async Task PlayersBuyFromEachOtherAtTheSameTimeAsync()
    {
        const int rounds = 10;
        var (first, second) = await this.EnterWorldAsync().ConfigureAwait(false);
        for (var round = 0; round < rounds; round++)
        {
            var firstItem = await this.AddStoreItemAsync(first, Currency.Zen, true).ConfigureAwait(false);
            var secondItem = await this.AddStoreItemAsync(second, Currency.Zen).ConfigureAwait(false);
            using var bothHandlePacket = new Barrier(2);
            await Task.WhenAll(
                Task.Run(() => HandlePacketAsync(first, second)),
                Task.Run(() => HandlePacketAsync(second, first))).WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);

            VerifyResult(first, second, ItemBuyResult.Success, secondItem);
            VerifyResult(second, first, ItemBuyResult.Success, firstItem);
            foreach (var (owner, item) in new[] { (first, secondItem), (second, firstItem) })
            {
                Assert.That(await owner.SaveProgressAsync().ConfigureAwait(false), Is.True);
                var savedItems = (await this.LoadAsync(owner).ConfigureAwait(false)).Characters.Single().Inventory!.Items;
                Assert.That(savedItems.Select(i => i.GetId()), Is.EquivalentTo(new[] { item.GetId() }));
                await owner.Inventory!.RemoveItemAsync(item).ConfigureAwait(false);
                await owner.PersistenceContext.DeleteAsync(item).ConfigureAwait(false);
            }

            async Task HandlePacketAsync(Player buyer, Player seller)
                => await buyer.RunPersistenceExclusiveAsync(async () =>
                {
                    bothHandlePacket.SignalAndWait();
                    await new BuyRequestAction().BuyItemAsync(buyer, seller, StoreSlot).ConfigureAwait(false);
                }).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The items of an offline store are sold as well, and it closes after the last one.
    /// </summary>
    /// <param name="currency">The currency of the price.</param>
    [Test]
    public async Task ItemOfOfflineStoreIsBoughtAsync([Values] Currency currency)
    {
        var (owner, buyer) = await this.EnterWorldAsync().ConfigureAwait(false);
        var item = await this.AddStoreItemAsync(owner, currency, true).ConfigureAwait(false);
        var jewels = currency == Currency.Jewel ? await this.AddJewelsAsync(buyer, 3).ConfigureAwait(false) : [];
        owner.SelectedCharacter!.StoreName = "offline";
        Assert.That(await owner.SaveProgressAsync().ConfigureAwait(false), Is.True);
        var (loginName, characterName) = (owner.Account!.LoginName, owner.SelectedCharacter.Name);
        this._players.Remove(owner);
        await owner.DisposeAsync().ConfigureAwait(false);

        var seller = new OfflineStorePlayer(this._game);
        this._players.Add(seller);
        Assert.That(await seller.InitializeAsync(loginName, characterName).ConfigureAwait(false), Is.True);
        Assert.That(seller.IsStoreClosed, Is.False);

        await BuyAsync(buyer, seller).ConfigureAwait(false);

        var boughtItem = seller.ShopStorage!.GetItem(StoreSlot) ?? buyer.Inventory!.Items.Single();
        Assert.That(boughtItem.GetId(), Is.EqualTo(item.GetId()));
        VerifyResult(buyer, seller, ItemBuyResult.Success, boughtItem);
        Assert.That(seller.IsStoreClosed, Is.True);
        await this.AssertSoldAsync(seller, buyer, item, currency, true, jewels).ConfigureAwait(false);
    }

    /// <summary>
    /// The login to an account is refused, because it's still logged in, and the connection stays at the login screen.
    /// The next login on this connection doesn't know anything of that anymore: neither the state which the refused
    /// account had at that time, nor its items, which the player of another account may pick up later.
    /// </summary>
    /// <param name="isSameAccount">If set to <c>true</c>, the next login is to the same account; otherwise, to another one.</param>
    [Test]
    public async Task RefusedAccountIsForgottenAsync([Values] bool isSameAccount)
    {
        const string password = "test";
        var (owner, other) = await this.EnterWorldAsync().ConfigureAwait(false);
        var dropped = (await this.AddJewelsAsync(owner, 2).ConfigureAwait(false)).First();
        foreach (var account in new[] { owner.Account!, other.Account! })
        {
            account.PasswordHash = BCrypt.Net.BCrypt.HashPassword(password, 4);
        }

        // Every account of the game has a vault. Without one, it's always loaded again.
        owner.Account!.Vault = owner.PersistenceContext.CreateNew<ItemStorage>();
        Assert.That(await owner.SaveProgressAsync().ConfigureAwait(false), Is.True);
        Assert.That(await other.SaveProgressAsync().ConfigureAwait(false), Is.True);

        var loginServer = new Mock<ILoginServer>();
        loginServer.SetupSequence(server => server.TryLoginAsync(It.IsAny<string>(), It.IsAny<byte>())).ReturnsAsync(false).ReturnsAsync(true);
        using var persistenceContext = this._contextProvider.CreateNewPlayerContext(this._configuration);
        await using var gameServer = LoginTestSetup.CreateGameServerContext(LoginTestSetup.CreatePersistence(persistenceContext), loginServer.Object);
        var visitor = new LoginTestPlayer(gameServer);
        await visitor.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        await new LoginAction().LoginAsync(visitor, owner.Account.LoginName, password).ConfigureAwait(false);
        Assert.That(visitor.Account, Is.Null);

        // The owner goes on: gets zen and drops an item.
        owner.Money += Price;
        await owner.Inventory!.RemoveItemAsync(dropped).ConfigureAwait(false);
        Assert.That(await owner.SaveProgressAsync().ConfigureAwait(false), Is.True);
        owner.PersistenceContext.Detach(dropped);

        await new LoginAction().LoginAsync(visitor, (isSameAccount ? owner : other).Account!.LoginName, password).ConfigureAwait(false);

        var inventory = visitor.Account?.Characters.Single().Inventory;
        Assert.That(inventory, Is.Not.Null);
        Assert.That(inventory!.Money, Is.EqualTo(isSameAccount ? StartMoney + Price : StartMoney));
        Assert.That(inventory.Items, Has.Count.EqualTo(isSameAccount ? 1 : 0));

        // The same as picking up the item.
        Assert.That(() => persistenceContext.Attach(dropped), Throws.Nothing);
    }

    /// <summary>
    /// When only some pieces of a dropped stack fit on the stack of the player, the others are picked up as an own stack.
    /// The database contains the same number of pieces as before.
    /// </summary>
    [Test]
    public async Task PiecesOfDropAreNotDuplicatedAsync()
    {
        var (dropper, player) = await this.EnterWorldAsync().ConfigureAwait(false);
        var definition = this._configuration.Items.First(item => item is { Group: 14, Number: 3 });
        var previousStackSize = definition.Durability;
        definition.Durability = 255;
        try
        {
            var dropped = await AddStackAsync(dropper, 200).ConfigureAwait(false);
            await AddStackAsync(player, 100).ConfigureAwait(false);
            Assert.That(await dropper.SaveProgressAsync().ConfigureAwait(false), Is.True);
            Assert.That(await player.SaveProgressAsync().ConfigureAwait(false), Is.True);

            // The same as a drop by the player.
            await dropper.Inventory!.RemoveItemAsync(dropped).ConfigureAwait(false);
            Assert.That(await dropper.SaveProgressAsync().ConfigureAwait(false), Is.True);
            dropper.PersistenceContext.Detach(dropped);
            var map = (await this._game.GetMapAsync((ushort)player.SelectedCharacter!.CurrentMap!.Number).ConfigureAwait(false))!;
            var drop = new DroppedItem(dropped, player.Position, map, dropper, null, true);

            var result = await drop.TryPickUpByAsync(player).ConfigureAwait(false);

            Assert.That(result.Success, Is.True);
            Assert.That(player.Inventory!.Items.Select(item => item.Durability), Is.EquivalentTo(new[] { 255d, 45d }));
            Assert.That(await player.SaveProgressAsync().ConfigureAwait(false), Is.True);
            var savedItems = (await this.LoadAsync(player).ConfigureAwait(false)).Characters.Single().Inventory!.Items;
            Assert.That(savedItems.Select(item => item.Durability), Is.EquivalentTo(new[] { 255d, 45d }));
        }
        finally
        {
            definition.Durability = previousStackSize;
        }

        async Task<Item> AddStackAsync(Player owner, int pieces)
        {
            var item = owner.PersistenceContext.CreateNew<Item>();
            item.Definition = definition;
            item.Durability = pieces;
            Assert.That(await owner.Inventory!.AddItemAsync(JewelSlot, item).ConfigureAwait(false), Is.True);
            return item;
        }
    }

    /// <summary>
    /// Thrown pieces which are picked up onto a stack are in the database at once, and their own row is gone.
    /// </summary>
    [Test]
    public async Task PiecesPickedUpOntoStackAreSavedAtOnceAsync()
    {
        var (dropper, player) = await this.EnterWorldAsync().ConfigureAwait(false);
        var definition = this._configuration.Items.First(item => item is { Group: 14, Number: 3 });
        var previousStackSize = definition.Durability;
        definition.Durability = 255;
        try
        {
            var dropped = await AddStackAsync(dropper, 20).ConfigureAwait(false);
            await AddStackAsync(player, 5).ConfigureAwait(false);
            await dropper.Inventory!.RemoveItemAsync(dropped).ConfigureAwait(false);
            Assert.That(await dropper.SaveProgressAsync().ConfigureAwait(false), Is.True);
            dropper.PersistenceContext.Detach(dropped);
            var map = (await this._game.GetMapAsync((ushort)player.SelectedCharacter!.CurrentMap!.Number).ConfigureAwait(false))!;

            var (success, _) = await new DroppedItem(dropped, player.Position, map, dropper, null, true).TryPickUpByAsync(player).ConfigureAwait(false);

            Assert.That(success, Is.True);
            var savedItems = (await this.LoadAsync(player).ConfigureAwait(false)).Characters.Single().Inventory!.Items;
            Assert.That(savedItems.Select(item => item.Durability), Is.EqualTo(new[] { 25d }));
            using var context = this._contextProvider.CreateNewContext(this._configuration);
            Assert.That(await context.GetByIdAsync<Item>(dropped.GetId()).ConfigureAwait(false), Is.Null);
        }
        finally
        {
            definition.Durability = previousStackSize;
        }

        async Task<Item> AddStackAsync(Player owner, int pieces)
        {
            var item = owner.PersistenceContext.CreateNew<Item>();
            item.Definition = definition;
            item.Durability = pieces;
            Assert.That(await owner.Inventory!.AddItemAsync(JewelSlot, item).ConfigureAwait(false), Is.True);
            Assert.That(await owner.SaveProgressAsync().ConfigureAwait(false), Is.True);
            return item;
        }
    }

    /// <summary>
    /// Thrown jewels which are picked up get their own slot next to the ones in the inventory, and are saved there at once.
    /// </summary>
    [Test]
    public async Task PickedUpJewelsAreSavedSeparatelyAsync()
    {
        var (dropper, player) = await this.EnterWorldAsync().ConfigureAwait(false);
        var dropped = (await this.AddJewelsAsync(dropper, 1).ConfigureAwait(false)).Single();
        await this.AddJewelsAsync(player, 1).ConfigureAwait(false);
        Assert.That(await player.SaveProgressAsync().ConfigureAwait(false), Is.True);
        Assert.That(await dropper.SaveProgressAsync().ConfigureAwait(false), Is.True);
        await dropper.Inventory!.RemoveItemAsync(dropped).ConfigureAwait(false);
        Assert.That(await dropper.SaveProgressAsync().ConfigureAwait(false), Is.True);
        dropper.PersistenceContext.Detach(dropped);
        var map = (await this._game.GetMapAsync((ushort)player.SelectedCharacter!.CurrentMap!.Number).ConfigureAwait(false))!;

        var (success, stackTarget) = await new DroppedItem(dropped, player.Position, map, dropper, null, true).TryPickUpByAsync(player).ConfigureAwait(false);

        Assert.That(success, Is.True);
        Assert.That(stackTarget, Is.Null);
        var savedItems = (await this.LoadAsync(player).ConfigureAwait(false)).Characters.Single().Inventory!.Items;
        Assert.That(savedItems.Select(item => item.Durability), Is.EqualTo(new[] { 1d, 1d }));
        Assert.That(savedItems.Select(item => item.GetId()), Does.Contain(dropped.GetId()));
    }

    private static async Task BuyAsync(Player buyer, Player seller, byte? slot = null)
        => await buyer.RunPersistenceExclusiveAsync(() => new BuyRequestAction().BuyItemAsync(buyer, seller, slot ?? StoreSlot)).ConfigureAwait(false);

    private static void VerifyResult(Player buyer, Player seller, ItemBuyResult result, Item? item)
        => Mock.Get(buyer.ViewPlugIns.GetPlugIn<IPlayerShopBuyRequestResultPlugIn>()!).Verify(view => view.ShowResultAsync(seller, result, item), Times.Once);

    private static ShopPrice CreatePrice(Currency currency, ItemDefinition jewel) => currency switch
    {
        Currency.Jewel => new ShopPrice(3, jewel),
        Currency.Coin => new ShopPrice(Price, CoinType: CashShopCoinType.WCoinC),
        _ => new ShopPrice(Price),
    };

    private async Task AssertSoldAsync(Player seller, Player buyer, Item item, Currency currency, bool hasOption, IReadOnlyCollection<Item> jewels)
    {
        Assert.That(await seller.SaveProgressAsync().ConfigureAwait(false), Is.True);
        Assert.That(await buyer.SaveProgressAsync().ConfigureAwait(false), Is.True);

        var savedSeller = await this.LoadAsync(seller).ConfigureAwait(false);
        var savedBuyer = await this.LoadAsync(buyer).ConfigureAwait(false);
        var sellerInventory = savedSeller.Characters.Single().Inventory!;
        var buyerInventory = savedBuyer.Characters.Single().Inventory!;
        var savedItem = buyerInventory.Items.Single();
        var paidZen = currency == Currency.Zen ? Price : 0;
        var paidCoins = currency == Currency.Coin ? Price : 0;
        Assert.Multiple(() =>
        {
            Assert.That(savedItem.GetId(), Is.EqualTo(item.GetId()));
            Assert.That(savedItem.Level, Is.EqualTo(7));
            Assert.That(savedItem.ItemSlot, Is.LessThan(StoreSlot));
            Assert.That(savedItem.StorePrice, Is.Null);
            Assert.That(savedItem.ItemOptions, Has.Count.EqualTo(hasOption ? 1 : 0));
            Assert.That(sellerInventory.Items.Select(i => i.GetId()), Is.EquivalentTo(jewels.Select(jewel => jewel.GetId())));
            Assert.That(sellerInventory.Money, Is.EqualTo(StartMoney + paidZen));
            Assert.That(buyerInventory.Money, Is.EqualTo(StartMoney - paidZen));
            Assert.That(savedSeller.WCoinC, Is.EqualTo(StartCoins + paidCoins));
            Assert.That(savedBuyer.WCoinC, Is.EqualTo(StartCoins - paidCoins));
        });
    }

    private async Task AssertNotSoldAsync(Player seller, Player buyer, Item item, Currency currency, IReadOnlyCollection<Item> jewels)
    {
        var price = CreatePrice(currency, this.GetJewel());
        Assert.Multiple(() =>
        {
            Assert.That(seller.ShopStorage!.StoreOpen, Is.True);
            Assert.That(seller.ShopStorage.GetItem(StoreSlot), Is.SameAs(item));
            Assert.That(item.GetStorePrice(), Is.EqualTo(price));
            Assert.That(buyer.Inventory!.Items, Is.EquivalentTo(jewels));
            Assert.That(jewels.Select(jewel => jewel.ItemSlot), Is.EqualTo(Enumerable.Range(JewelSlot, jewels.Count)));
        });

        // The purchase saved both players already, but they must also be able to save whatever comes next.
        for (var i = 0; i < 2; i++)
        {
            var savedSeller = await this.LoadAsync(seller).ConfigureAwait(false);
            var savedBuyer = await this.LoadAsync(buyer).ConfigureAwait(false);
            var sellerInventory = savedSeller.Characters.Single().Inventory!;
            var buyerInventory = savedBuyer.Characters.Single().Inventory!;
            var savedItem = sellerInventory.Items.Single();
            Assert.Multiple(() =>
            {
                Assert.That(savedItem.GetId(), Is.EqualTo(item.GetId()));
                Assert.That(savedItem.ItemSlot, Is.EqualTo(StoreSlot));
                Assert.That(savedItem.GetStorePrice()?.Amount, Is.EqualTo(price.Amount));
                Assert.That(savedItem.GetStorePrice()?.Kind, Is.EqualTo(price.Kind));
                Assert.That(savedItem.ItemOptions, Has.Count.EqualTo(1));
                Assert.That(
                    buyerInventory.Items.Select(jewel => (jewel.GetId(), jewel.ItemSlot)),
                    Is.EquivalentTo(jewels.Select(jewel => (jewel.GetId(), jewel.ItemSlot))));
                Assert.That(sellerInventory.Money, Is.EqualTo(StartMoney));
                Assert.That(buyerInventory.Money, Is.EqualTo(StartMoney));
                Assert.That(savedSeller.WCoinC, Is.EqualTo(StartCoins));
                Assert.That(savedBuyer.WCoinC, Is.EqualTo(StartCoins));
            });

            Assert.That(await seller.SaveProgressAsync().ConfigureAwait(false), Is.True);
            Assert.That(await buyer.SaveProgressAsync().ConfigureAwait(false), Is.True);
        }

        // Their contexts still track the returned items, so that later changes are saved, too.
        item.Durability = 3;
        jewels.First().Durability = 0;
        Assert.That(await seller.SaveProgressAsync().ConfigureAwait(false), Is.True);
        Assert.That(await buyer.SaveProgressAsync().ConfigureAwait(false), Is.True);
        var changedItem = (await this.LoadAsync(seller).ConfigureAwait(false)).Characters.Single().Inventory!.Items.Single();
        var changedJewels = (await this.LoadAsync(buyer).ConfigureAwait(false)).Characters.Single().Inventory!.Items;
        Assert.That(changedItem.Durability, Is.EqualTo(3));
        Assert.That(changedJewels.Count(jewel => jewel.Durability == 0), Is.EqualTo(1));
    }

    private async Task<Account> LoadAsync(Player player)
    {
        using var context = this._contextProvider.CreateNewPlayerContext(this._configuration);
        return (await context.GetAccountByLoginNameAsync(player.Account!.LoginName).ConfigureAwait(false))!;
    }

    private async Task<Item> AddStoreItemAsync(Player seller, Currency currency, bool hasOption = false, byte? slot = null)
    {
        // The same as a picked up drop: it's in the persistence context of the seller, but not yet in the database.
        var definition = this._configuration.Items.First(item => item is { Group: 0, Width: 1 } && item.PossibleItemOptions.Any());
        var item = seller.PersistenceContext.CreateNew<Item>();
        item.Definition = definition;
        item.Durability = definition.Durability;
        item.Level = 7;
        if (hasOption)
        {
            var link = seller.PersistenceContext.CreateNew<ItemOptionLink>();
            link.ItemOption = definition.PossibleItemOptions.First().PossibleOptions.First();
            item.ItemOptions.Add(link);
        }

        item.SetStorePrice(CreatePrice(currency, this.GetJewel()));
        seller.ShopStorage!.StoreOpen = false;
        Assert.That(await seller.ShopStorage.AddItemAsync(slot ?? StoreSlot, item).ConfigureAwait(false), Is.True);
        seller.ShopStorage.StoreOpen = true;
        return item;
    }

    private async Task<IReadOnlyCollection<Item>> AddJewelsAsync(Player player, int count)
    {
        var jewels = new List<Item>();
        for (var i = 0; i < count; i++)
        {
            var jewel = player.PersistenceContext.CreateNew<Item>();
            jewel.Definition = this.GetJewel();
            jewel.Durability = 1;
            Assert.That(await player.Inventory!.AddItemAsync((byte)(JewelSlot + i), jewel).ConfigureAwait(false), Is.True);
            jewels.Add(jewel);
        }

        return jewels;
    }

    private ItemDefinition GetJewel() => this._configuration.Items.Single(item => item is { Group: 14, Number: 13 });

    private GameContext CreateGame()
    {
        var mapInitializer = new MapInitializer(this._configuration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var plugInManager = GameContextTestHelper.CreatePlugInManager(
            new PlugInConfiguration { TypeId = typeof(PlayerShopCurrenciesFeaturePlugIn).GUID, IsActive = false },
            new PlugInConfiguration { TypeId = typeof(StartingInventoryExtensionsPlugIn).GUID, IsActive = false });
        var game = new GameContext(this._configuration, this._faults, mapInitializer, NullLoggerFactory.Instance, plugInManager, NullDropGenerator.Instance, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = game.PlugInManager;
        mapInitializer.PathFinderPool = game.PathFinderPool;
        var currencies = new PlayerShopCurrenciesConfiguration { IsWCoinCAllowed = true };
        currencies.PriceItems.Add(this.GetJewel());
        game.FeaturePlugIns.AddPlugIn(new PlayerShopCurrenciesFeaturePlugIn { Configuration = currencies }, true);
        return game;
    }

    private async Task<(Player Seller, Player Buyer)> EnterWorldAsync()
        => (await this.CreatePlayerAsync().ConfigureAwait(false), await this.CreatePlayerAsync().ConfigureAwait(false));

    private async Task<Player> CreatePlayerAsync()
    {
        var name = $"store{Interlocked.Increment(ref _lastAccount):000}";
        using (var context = this._contextProvider.CreateNewPlayerContext(this._configuration))
        {
            var account = context.CreateNew<Account>();
            account.LoginName = name;
            account.PasswordHash = "none";
            account.WCoinC = StartCoins;
            var character = context.CreateNew<Character>();
            character.Name = name;
            character.CharacterClass = this._configuration.CharacterClasses.First(c => c.CanGetCreated && c.HomeMap is not null);
            character.CurrentMap = character.CharacterClass.HomeMap;
            character.PositionX = 135;
            character.PositionY = 125;
            foreach (var attribute in character.CharacterClass.StatAttributes)
            {
                character.Attributes.Add(context.CreateNew<StatAttribute>(attribute.Attribute, attribute.BaseValue));
            }

            character.Inventory = context.CreateNew<ItemStorage>();
            character.Inventory.Money = StartMoney;
            account.Characters.Add(character);
            Assert.That(await context.SaveChangesAsync().ConfigureAwait(false), Is.True);
        }

        var player = new LoginTestPlayer(this._game);
        this._players.Add(player);
        player.Account = await player.PersistenceContext.GetAccountByLoginNameAsync(name).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.Authenticated).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.CharacterSelection).ConfigureAwait(false);
        await player.SetSelectedCharacterAsync(player.Account!.Characters.Single()).ConfigureAwait(false);
        return player;
    }

    private sealed class OneDatabaseSettingProvider(string connectionString) : IDatabaseConnectionSettingProvider
    {
        public Task? Initialization => null;

        public Task InitializeAsync(CancellationToken cancellationToken)
            => cancellationToken.IsCancellationRequested ? Task.FromCanceled(cancellationToken) : Task.CompletedTask;

        public ConnectionSetting GetConnectionSetting<TContextType>()
            where TContextType : DbContext
            => this.GetConnectionSetting(typeof(TContextType));

        public ConnectionSetting GetConnectionSetting(Type contextType)
            => new() { ContextTypeName = contextType.FullName, ConnectionString = connectionString, DatabaseEngine = DatabaseEngine.Npgsql };
    }
}
