// <copyright file="GlobalMarketPostgreSqlTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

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
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.GlobalMarket;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Views.Inventory;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.EntityFramework;
using MUnique.OpenMU.Persistence.EntityFramework.Json;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests the global market with real accounts in a PostgreSQL database: whatever happens, every item exists exactly
/// once, the database contains what the players have, and they can still save their progress.
/// Set <c>OPENMU_TEST_POSTGRES</c> to the connection string of a disposable PostgreSQL server, with a user which
/// may create databases, to run it. It creates a database with a unique name and drops it afterwards.
/// </summary>
[TestFixture]
[NonParallelizable]
public class GlobalMarketPostgreSqlTest
{
    private const string Bless = "14-13-0";
    private const string Medal = "14-11-5";
    private const string Kundun = "14-11-10";
    private const int MaximumListings = 3;

    private static int _lastAccount;

    private readonly string _databaseName = "openmu_market_" + Guid.NewGuid().ToString("N");
    private readonly List<Player> _players = [];
    private readonly Dictionary<Player, string> _loginNames = [];
    private IDisposable? _connectionSettings;
    private string _connectionString = string.Empty;
    private PersistenceContextProvider _contextProvider = null!;
    private PlayerStoreFaultContextProvider _faults = null!;
    private GameConfiguration _configuration = null!;
    private GameContext _game = null!;
    private int _createdItems;
    private readonly Dictionary<string, long> _rowsOfConfiguration = [];

    /// <summary>
    /// Creates the database with all migrations and the data of version 0.95d.
    /// </summary>
    [OneTimeSetUp]
    public async Task CreateDatabaseAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable("OPENMU_TEST_POSTGRES");
        if (string.IsNullOrEmpty(connectionString))
        {
            Assert.Ignore("Set OPENMU_TEST_POSTGRES to run the PostgreSQL tests of the global market.");
        }

        // The migrations read the role names from 'User Id=...;' and their passwords from 'Password=...;'.
        var server = new NpgsqlConnectionStringBuilder(connectionString);
        this._connectionString = $"Server={server.Host};Port={server.Port};User Id={server.Username};Password={server.Password};Database={this._databaseName};Command Timeout=120;";
        this._connectionSettings = ConnectionConfigurator.UseTemporarily(new OneDatabaseSettingProvider(this._connectionString));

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
        await new Persistence.Initialization.Version095d.DataInitialization(this._contextProvider, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);

        this._contextProvider.ResetCache();
        this._faults = new PlayerStoreFaultContextProvider(this._contextProvider);
        using var context = this._contextProvider.CreateNewConfigurationContext();
        this._configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).Single();
        this._game = this.CreateGame();

        // The game delivers the payments now, and then not anymore during the tests, which count what is on the market.
        await GlobalMarketPlugIn.GetActive(this._game)!.ExecuteTaskAsync(this._game).ConfigureAwait(false);
        foreach (var table in new[] { "Item", "ItemStorage", "ItemOptionLink", "MarketListing" })
        {
            // The items of the merchants are in the same tables.
            this._rowsOfConfiguration[table] = await this.CountAsync($"""select count(*) from data."{table}" """).ConfigureAwait(false);
        }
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
    /// Empties the market and starts counting the items.
    /// </summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        const string storagesOfMerchants = """select "MerchantStoreId" from config."MonsterDefinition" where "MerchantStoreId" is not null""";
        await this.ExecuteAsync($"""delete from data."Account"; delete from data."ItemStorage" where "Id" not in ({storagesOfMerchants}); delete from data."Item" where "ItemStorageId" is null;""").ConfigureAwait(false);
        this._createdItems = 0;
    }

    /// <summary>
    /// Disposes the players of the test.
    /// </summary>
    [TearDown]
    public async Task DisposePlayersAsync()
    {
        if (this._faults is not null)
        {
            this._faults.MarketFault = TradeSaveFault.None;
            this._faults.IsItemSearchFailing = false;
            this._faults.UnsaveablePlayers.Clear();
        }

        foreach (var player in this._players)
        {
            await player.DisposeAsync().ConfigureAwait(false);
        }

        this._players.Clear();
    }

    /// <summary>
    /// The whole way of an item: the seller puts it on the market and leaves the game, the buyer pays with whole items
    /// and a part of a stack, and the seller gets the payment after coming back.
    /// </summary>
    [Test]
    public async Task ItemIsSoldWhileSellerIsAwayAsync()
    {
        var (seller, buyer) = (await this.CreatePlayerAsync().ConfigureAwait(false), await this.CreatePlayerAsync().ConfigureAwait(false));
        var sword = await this.AddSwordAsync(seller).ConfigureAwait(false);
        var swordSlot = sword.ItemSlot;
        var jewels = new[] { await this.AddAsync(buyer, Bless).ConfigureAwait(false), await this.AddAsync(buyer, Bless).ConfigureAwait(false), await this.AddAsync(buyer, Bless).ConfigureAwait(false) };
        var box = await this.AddAsync(buyer, Kundun).ConfigureAwait(false);
        var medals = await this.AddAsync(buyer, Medal, 5).ConfigureAwait(false);

        Assert.That(await SellAsync(seller, sword, (Bless, 2), (Medal, 3), (Kundun, 1)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));

        Assert.That(seller.Inventory!.Items, Is.Empty);
        Mock.Get(seller.ViewPlugIns.GetPlugIn<IItemRemovedPlugIn>()!).Verify(v => v.RemoveItemAsync(swordSlot), Times.Once);
        var listing = (await this.GetListingsOnSaleAsync().ConfigureAwait(false)).Single();
        Assert.That(listing.SellerName, Is.EqualTo(seller.Name));
        await this.AssertDatabaseIsRightAsync(1, seller, buyer).ConfigureAwait(false);
        await this.LeaveAsync(seller).ConfigureAwait(false);

        Assert.That(await GlobalMarketActions.BuyAsync(buyer, listing.GetId()).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));

        var bought = buyer.Inventory!.Items.Single(item => item.GetId() == sword.GetId());
        Assert.Multiple(() =>
        {
            Assert.That(bought.Level, Is.EqualTo(7));
            Assert.That(bought.HasSkill, Is.True);
            Assert.That(bought.ItemOptions, Has.Count.EqualTo(1));
            Assert.That(bought.ItemOptions.Single().ItemOption, Is.Not.Null);
            Assert.That(medals.Durability, Is.EqualTo(2));
            Assert.That(buyer.Inventory.Items, Does.Not.Contain(box));
            Assert.That(jewels.Count(jewel => buyer.Inventory.Items.Contains(jewel)), Is.EqualTo(1));
        });
        Mock.Get(buyer.ViewPlugIns.GetPlugIn<IItemAppearPlugIn>()!).Verify(v => v.ItemAppearAsync(bought), Times.Once);
        Mock.Get(buyer.ViewPlugIns.GetPlugIn<IItemDurabilityChangedPlugIn>()!).Verify(v => v.ItemDurabilityChangedAsync(medals, false), Times.Once);
        Assert.That(await this.GetListingsOnSaleAsync().ConfigureAwait(false), Is.Empty);
        this._createdItems++; // the stack was split
        await this.AssertDatabaseIsRightAsync(4, buyer).ConfigureAwait(false);

        var returned = await this.EnterAgainAsync(seller).ConfigureAwait(false);
        await new GlobalMarketPlugIn().ExecuteTaskAsync(this._game).ConfigureAwait(false);

        var payment = returned.Inventory!.Items.ToList();
        Assert.That(payment.Select(item => (item.Definition!.Number, item.Level, item.Durability)), Is.EquivalentTo(new[] { ((short)13, (byte)0, 1.0), ((short)13, (byte)0, 1.0), ((short)11, (byte)5, 3.0), ((short)11, (byte)10, 1.0) }));
        Assert.That(await this.CountRowsAsync("MarketListing").ConfigureAwait(false), Is.Zero);
        await this.AssertDatabaseIsRightAsync(0, buyer, returned).ConfigureAwait(false);
        Assert.That(await this.CountRowsAsync("ItemStorage").ConfigureAwait(false), Is.EqualTo(2));
    }

    /// <summary>
    /// An item which was taken off the market is like before: it can be changed, moved, sold again and deleted.
    /// </summary>
    [Test]
    public async Task ItemIsTakenBackAndUsedAgainAsync()
    {
        var player = await this.CreatePlayerAsync().ConfigureAwait(false);
        var sword = await this.AddSwordAsync(player).ConfigureAwait(false);
        for (var round = 0; round < 3; round++)
        {
            var item = player.Inventory!.Items.Single();
            Assert.That(await SellAsync(player, item, (Bless, 1)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
            if (round == 1)
            {
                // Without it, the next save only happens after the item came back.
                Assert.That(await player.SaveProgressAsync().ConfigureAwait(false), Is.True);
            }

            var listing = (await this.GetListingsOnSaleAsync().ConfigureAwait(false)).Single();
            Assert.That(await GlobalMarketActions.TakeAsync(player, listing.GetId()).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
            Assert.That(await GlobalMarketActions.TakeAsync(player, listing.GetId()).ConfigureAwait(false), Is.EqualTo(MarketActionResult.ListingNotAvailable));

            item = player.Inventory.Items.Single();
            Assert.That(item.GetId(), Is.EqualTo(sword.GetId()));
            item.Level = (byte)(8 + round);
            await player.Inventory.RemoveItemAsync(item).ConfigureAwait(false);
            Assert.That(await player.Inventory.AddItemAsync((byte)(20 + round), item).ConfigureAwait(false), Is.True);
            await this.AssertDatabaseIsRightAsync(0, player).ConfigureAwait(false);
        }

        // The vault is another storage, so the item changes its owner there.
        var taken = player.Inventory!.Items.Single();
        player.Account!.Vault = player.PersistenceContext.CreateNew<ItemStorage>();
        await player.Inventory.RemoveItemAsync(taken).ConfigureAwait(false);
        player.Account.Vault.Items.Add(taken);
        Assert.That(await player.SaveProgressAsync().ConfigureAwait(false), Is.True);
        var account = await this.LoadAsync(player).ConfigureAwait(false);
        Assert.That(account.Vault!.Items.Single().GetId(), Is.EqualTo(sword.GetId()));
        Assert.That(account.Vault.Items.Single().ItemOptions, Has.Count.EqualTo(1));

        player.Account.Vault.Items.Remove(taken);
        await player.PersistenceContext.DeleteAsync(taken).ConfigureAwait(false);
        Assert.That(await player.SaveProgressAsync().ConfigureAwait(false), Is.True);
        Assert.That(await this.CountRowsAsync("Item").ConfigureAwait(false), Is.Zero);
        Assert.That(await this.CountRowsAsync("ItemOptionLink").ConfigureAwait(false), Is.Zero);
    }

    /// <summary>
    /// Several players buy the same item at the same moment, while the seller takes it back. Exactly one of them gets it,
    /// and only the buyer who got it paid.
    /// </summary>
    [Test]
    public async Task OnlyOneGetsTheItemAsync()
    {
        var seller = await this.CreatePlayerAsync().ConfigureAwait(false);
        var buyers = new List<Player>();
        for (var i = 0; i < 4; i++)
        {
            buyers.Add(await this.CreatePlayerAsync().ConfigureAwait(false));
            for (var jewel = 0; jewel < 10; jewel++)
            {
                await this.AddAsync(buyers[i], Bless).ConfigureAwait(false);
            }
        }

        var outcomes = new HashSet<bool>();
        for (var round = 0; round < 10; round++)
        {
            var sword = await this.AddSwordAsync(seller).ConfigureAwait(false);
            Assert.That(await SellAsync(seller, sword, (Bless, 1)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
            var listingId = (await this.GetListingsOnSaleAsync().ConfigureAwait(false)).Single().GetId();
            var jewelsBefore = buyers.Select(CountJewels).ToList();

            using var start = new Barrier(buyers.Count + 1);
            var isWithSeller = round % 2 == 0;
            var actions = buyers
                .Select(buyer => Task.Run(async () =>
                {
                    start.SignalAndWait();
                    return await GlobalMarketActions.BuyAsync(buyer, listingId).ConfigureAwait(false);
                }))
                .Append(Task.Run(async () =>
                {
                    start.SignalAndWait();
                    return isWithSeller ? await GlobalMarketActions.TakeAsync(seller, listingId).ConfigureAwait(false) : MarketActionResult.ListingNotAvailable;
                }))
                .ToList();
            var results = await Task.WhenAll(actions).WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);

            var isTakenBack = seller.Inventory!.Items.Any(item => item.GetId() == sword.GetId());
            outcomes.Add(isTakenBack);
            for (var i = 0; i < buyers.Count; i++)
            {
                var hasSword = buyers[i].Inventory!.Items.Any(item => item.GetId() == sword.GetId());
                Assert.That(results[i], Is.EqualTo(hasSword ? MarketActionResult.Success : MarketActionResult.ListingNotAvailable));
                Assert.That(CountJewels(buyers[i]), Is.EqualTo(jewelsBefore[i] - (hasSword ? 1 : 0)));
            }

            Assert.That(results.Take(buyers.Count).Count(result => result == MarketActionResult.Success), Is.EqualTo(isTakenBack ? 0 : 1));

            // The seller may have taken the payment already, when the purchase was faster.
            var isPaymentOnMarket = await this.CountRowsAsync("MarketListing").ConfigureAwait(false) == 1;
            await this.AssertDatabaseIsRightAsync(isPaymentOnMarket ? 1 : 0, [seller, .. buyers]).ConfigureAwait(false);
            if (isPaymentOnMarket)
            {
                Assert.That(await GlobalMarketActions.TakeAsync(seller, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
            }

            foreach (var owner in buyers.Append(seller))
            {
                foreach (var item in owner.Inventory!.Items.Where(item => item.Definition!.Group == 0).ToList())
                {
                    await owner.Inventory.RemoveItemAsync(item).ConfigureAwait(false);
                    await owner.PersistenceContext.DeleteAsync(item).ConfigureAwait(false);
                    this._createdItems--;
                }
            }
        }

        TestContext.Out.WriteLine($"Outcomes (true = the seller was the fastest): {string.Join(", ", outcomes)}");

        static int CountJewels(Player player) => player.Inventory!.Items.Count(item => item.Definition is { Group: 14, Number: 13 });
    }

    /// <summary>
    /// The connection to the database is lost before or after the items were moved. The game finds out what happened,
    /// so the players have what the database contains.
    /// </summary>
    /// <param name="action">The action during which it happens.</param>
    /// <param name="fault">The kind of failure.</param>
    [Test]
    public async Task LostConnectionLosesNothingAsync(
        [Values("sell", "sellPart", "buy", "take", "collect")] string action,
        [Values((int)TradeSaveFault.ThrowsBeforeSaving, (int)TradeSaveFault.ReturnsFalse, (int)TradeSaveFault.ThrowsAfterSaving)] int fault)
    {
        var (seller, buyer) = (await this.CreatePlayerAsync().ConfigureAwait(false), await this.CreatePlayerAsync().ConfigureAwait(false));
        var act = await this.PrepareAsync(action, seller, buyer).ConfigureAwait(false);
        this._faults.MarketFault = (TradeSaveFault)fault;

        var result = await act().ConfigureAwait(false);

        this._faults.MarketFault = TradeSaveFault.None;
        var isDone = (TradeSaveFault)fault == TradeSaveFault.ThrowsAfterSaving;
        Assert.That(result == MarketActionResult.Success, Is.EqualTo(isDone));
        if (!isDone)
        {
            await this.AssertDatabaseIsRightAsync(null, seller, buyer).ConfigureAwait(false);
            Assert.That(await act().ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
        }

        this._createdItems += action is "buy" or "sellPart" ? 1 : 0; // the stack was split
        await this.AssertDatabaseIsRightAsync(action switch { "sell" or "sellPart" => 1, "buy" => 2, _ => 0 }, seller, buyer).ConfigureAwait(false);
    }

    /// <summary>
    /// When the database doesn't answer anymore, nobody knows where the items are. So the player is disconnected and gets
    /// with the next login what the database contains.
    /// </summary>
    /// <param name="action">The action during which it happens.</param>
    /// <param name="isMoved">If set to <c>true</c>, the items were moved before the connection was lost.</param>
    [Test]
    public async Task PlayerIsDisconnectedWhenResultIsUnknownAsync([Values("sell", "sellPart", "buy", "take", "collect")] string action, [Values] bool isMoved)
    {
        var (seller, buyer) = (await this.CreatePlayerAsync().ConfigureAwait(false), await this.CreatePlayerAsync().ConfigureAwait(false));
        var act = await this.PrepareAsync(action, seller, buyer).ConfigureAwait(false);
        var player = action == "buy" ? buyer : seller;
        var other = action == "buy" ? seller : buyer;
        (this._faults.MarketFault, this._faults.IsItemSearchFailing) = (isMoved ? TradeSaveFault.ThrowsAfterSaving : TradeSaveFault.ThrowsBeforeSaving, true);

        Assert.That(await act().ConfigureAwait(false), Is.EqualTo(MarketActionResult.Failed));

        (this._faults.MarketFault, this._faults.IsItemSearchFailing) = (TradeSaveFault.None, false);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
        Assert.That(other.PlayerState.CurrentState, Is.EqualTo(PlayerState.EnteredWorld));
        this._createdItems += action is "buy" or "sellPart" && isMoved ? 1 : 0; // the stack was split
        var returned = await this.EnterAgainAsync(player).ConfigureAwait(false);
        await this.AssertDatabaseIsRightAsync(null, returned, other).ConfigureAwait(false);
    }

    /// <summary>
    /// When the progress of the player can't be saved, nothing is moved.
    /// </summary>
    /// <param name="action">The action.</param>
    [Test]
    public async Task NothingIsMovedWhenPlayerCantBeSavedAsync([Values("sell", "sellPart", "buy", "take", "collect")] string action)
    {
        var (seller, buyer) = (await this.CreatePlayerAsync().ConfigureAwait(false), await this.CreatePlayerAsync().ConfigureAwait(false));
        var act = await this.PrepareAsync(action, seller, buyer).ConfigureAwait(false);
        this._faults.UnsaveablePlayers.Add(seller.PersistenceContext);
        this._faults.UnsaveablePlayers.Add(buyer.PersistenceContext);

        Assert.That(await act().ConfigureAwait(false), Is.EqualTo(MarketActionResult.Failed));

        this._faults.UnsaveablePlayers.Clear();
        await this.AssertDatabaseIsRightAsync(null, seller, buyer).ConfigureAwait(false);
        Assert.That(await act().ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
    }

    /// <summary>
    /// A payment which doesn't fit completely into the inventory comes in parts.
    /// </summary>
    [Test]
    public async Task PaymentWaitsForSpaceAsync()
    {
        var (seller, buyer) = (await this.CreatePlayerAsync().ConfigureAwait(false), await this.CreatePlayerAsync().ConfigureAwait(false));
        var sword = await this.AddSwordAsync(seller).ConfigureAwait(false);
        for (var i = 0; i < 3; i++)
        {
            await this.AddAsync(buyer, Bless).ConfigureAwait(false);
        }

        Assert.That(await SellAsync(seller, sword, (Bless, 3)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
        var listingId = (await this.GetListingsOnSaleAsync().ConfigureAwait(false)).Single().GetId();
        Assert.That(await GlobalMarketActions.BuyAsync(buyer, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
        var freeSlots = seller.Inventory!.FreeSlots.Count();
        for (var i = 0; i < freeSlots; i++)
        {
            await this.AddAsync(seller, Kundun).ConfigureAwait(false);
        }

        Assert.That(await GlobalMarketActions.TakeAsync(seller, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.InventoryFull));
        await this.AssertDatabaseIsRightAsync(3, seller, buyer).ConfigureAwait(false);

        await this.DeleteAsync(seller, 2).ConfigureAwait(false);
        Assert.That(await GlobalMarketActions.TakeAsync(seller, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.InventoryFull));
        await this.AssertDatabaseIsRightAsync(1, seller, buyer).ConfigureAwait(false);

        await this.DeleteAsync(seller, 1).ConfigureAwait(false);
        Assert.That(await GlobalMarketActions.TakeAsync(seller, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
        await this.AssertDatabaseIsRightAsync(0, seller, buyer).ConfigureAwait(false);
        Assert.That(seller.Inventory.Items.Count(item => item.Definition!.Number == 13), Is.EqualTo(3));
    }

    /// <summary>
    /// An account can't have more listings than configured, and the payments which wait count as well.
    /// </summary>
    [Test]
    public async Task ListingsAreLimitedAsync()
    {
        var seller = await this.CreatePlayerAsync().ConfigureAwait(false);
        for (var i = 0; i < MaximumListings; i++)
        {
            Assert.That(await SellAsync(seller, await this.AddAsync(seller, Kundun).ConfigureAwait(false), (Bless, 1)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
        }

        var item = await this.AddAsync(seller, Kundun).ConfigureAwait(false);
        Assert.That(await SellAsync(seller, item, (Bless, 1)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.TooManyListings));
        await this.AssertDatabaseIsRightAsync(MaximumListings, seller).ConfigureAwait(false);
    }

    /// <summary>
    /// One medal of a stack is sold, and the other ones come back after they weren't sold in time.
    /// </summary>
    [Test]
    public async Task PartsOfStackAreSoldAsync()
    {
        var (seller, buyer) = (await this.CreatePlayerAsync().ConfigureAwait(false), await this.CreatePlayerAsync().ConfigureAwait(false));
        var medals = await this.AddAsync(seller, Medal, 5).ConfigureAwait(false);
        await this.AddAsync(buyer, Bless).ConfigureAwait(false);

        Assert.That(await SellPiecesAsync(seller, medals, 1).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
        this._createdItems++;
        Assert.That(medals.Durability, Is.EqualTo(4));
        await this.AssertDatabaseIsRightAsync(1, seller, buyer).ConfigureAwait(false);
        var listingId = (await this.GetListingsOnSaleAsync().ConfigureAwait(false)).Single().GetId();
        Assert.That(await GlobalMarketActions.BuyAsync(buyer, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
        Assert.That(buyer.Inventory!.Items.Select(item => (item.Definition!.Number, item.Level, item.Durability)), Is.EqualTo(new[] { ((short)11, (byte)5, 1.0) }));
        await this.AssertDatabaseIsRightAsync(1, seller, buyer).ConfigureAwait(false);
        Assert.That(await GlobalMarketActions.TakeAsync(seller, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));

        Assert.That(await SellPiecesAsync(seller, medals, 3).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
        this._createdItems++;
        await this.AddAsync(buyer, Bless).ConfigureAwait(false);
        await this.ExecuteAsync("""update data."MarketListing" set "CreatedAt" = "CreatedAt" - interval '1 day' """).ConfigureAwait(false);
        listingId = (await this.GetListingsOnSaleAsync().ConfigureAwait(false)).Single().GetId();
        Assert.That(await GlobalMarketActions.BuyAsync(buyer, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.ListingNotAvailable));
        await this.AssertDatabaseIsRightAsync(1, seller, buyer).ConfigureAwait(false);

        await new GlobalMarketPlugIn().ExecuteTaskAsync(this._game).ConfigureAwait(false);

        Assert.That(seller.Inventory!.Items.Where(item => item.Definition!.Number == 11).Select(item => item.Durability), Is.EquivalentTo(new[] { 1.0, 3.0 }));
        Assert.That(await this.CountRowsAsync("MarketListing").ConfigureAwait(false), Is.Zero);
        await this.AssertDatabaseIsRightAsync(0, seller, buyer).ConfigureAwait(false);
    }

    private static Task<MarketActionResult> SellPiecesAsync(Player seller, Item item, int pieces)
        => GlobalMarketActions.SellAsync(seller, item.GetId(), MarketItemDescription.Create(item).GetVersion(), new Dictionary<string, int> { [Bless] = 1 }, pieces).AsTask();

    private static Task<MarketActionResult> SellAsync(Player seller, Item item, params (string Currency, int Amount)[] price)
        => GlobalMarketActions.SellAsync(seller, item.GetId(), MarketItemDescription.Create(item).GetVersion(), price.ToDictionary(part => part.Currency, part => part.Amount)).AsTask();

    /// <summary>
    /// Prepares everything for an action.
    /// </summary>
    private async Task<Func<Task<MarketActionResult>>> PrepareAsync(string action, Player seller, Player buyer)
    {
        var sword = await this.AddSwordAsync(seller).ConfigureAwait(false);
        await this.AddAsync(buyer, Bless).ConfigureAwait(false);
        await this.AddAsync(buyer, Medal, action == "collect" ? 3 : 5).ConfigureAwait(false);
        if (action == "sell")
        {
            return () => SellAsync(seller, sword, (Bless, 1), (Medal, 3));
        }

        if (action == "sellPart")
        {
            var medals = await this.AddAsync(seller, Medal, 5).ConfigureAwait(false);
            return () => SellPiecesAsync(seller, medals, 2);
        }

        Assert.That(await SellAsync(seller, sword, (Bless, 1), (Medal, 3)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
        var listingId = (await this.GetListingsOnSaleAsync().ConfigureAwait(false)).Single().GetId();
        if (action == "buy")
        {
            return () => GlobalMarketActions.BuyAsync(buyer, listingId).AsTask();
        }

        if (action == "collect")
        {
            Assert.That(await GlobalMarketActions.BuyAsync(buyer, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
        }

        return () => GlobalMarketActions.TakeAsync(seller, listingId).AsTask();
    }

    /// <summary>
    /// The players can save, the database contains exactly their items with the same values, and all other items are on the market.
    /// </summary>
    private async Task AssertDatabaseIsRightAsync(int? itemsOnMarket, params Player[] players)
    {
        var itemsOfPlayers = 0;
        foreach (var player in players)
        {
            Assert.That(await player.SaveProgressAsync().ConfigureAwait(false), Is.True);
            var saved = (await this.LoadAsync(player).ConfigureAwait(false)).Characters.Single().Inventory!.Items;
            Assert.That(saved.Select(Describe), Is.EquivalentTo(player.Inventory!.Items.Select(Describe)));
            itemsOfPlayers += saved.Count;
        }

        var actualOnMarket = await this.CountAsync("""select count(*) from data."Item" i join data."MarketListing" l on l."StorageId" = i."ItemStorageId" """).ConfigureAwait(false);
        Assert.That(actualOnMarket, itemsOnMarket is { } expected ? Is.EqualTo(expected) : Is.GreaterThanOrEqualTo(0));
        Assert.That(itemsOfPlayers + actualOnMarket, Is.EqualTo(this._createdItems));
        Assert.That(await this.CountRowsAsync("Item").ConfigureAwait(false), Is.EqualTo(this._createdItems));

        static (Guid Id, byte Slot, byte Level, double Durability, int Options) Describe(Item item)
            => (item.GetId(), item.ItemSlot, item.Level, item.Durability, item.ItemOptions.Count);
    }

    private async Task<IReadOnlyList<MarketListing>> GetListingsOnSaleAsync()
    {
        using var context = this._contextProvider.CreateNewPlayerContext(this._configuration);
        return await context.GetMarketListingsOnSaleAsync(100).ConfigureAwait(false);
    }

    private async Task<long> CountRowsAsync(string table)
        => await this.CountAsync($"""select count(*) from data."{table}" """).ConfigureAwait(false) - this._rowsOfConfiguration[table];

    private async Task<long> CountAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(this._connectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync().ConfigureAwait(false))!;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(this._connectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    private async Task<Account> LoadAsync(Player player)
    {
        using var context = this._contextProvider.CreateNewPlayerContext(this._configuration);
        return (await context.GetAccountByLoginNameAsync(player.Account!.LoginName).ConfigureAwait(false))!;
    }

    private async Task DeleteAsync(Player player, int count)
    {
        foreach (var item in player.Inventory!.Items.Where(item => item.Level > 0).Take(count).ToList())
        {
            await player.Inventory.RemoveItemAsync(item).ConfigureAwait(false);
            await player.PersistenceContext.DeleteAsync(item).ConfigureAwait(false);
            this._createdItems--;
        }
    }

    private Task<Item> AddAsync(Player player, string currencyKey, int pieces = 1)
    {
        var currency = MarketCurrency.All.Single(c => c.Key == currencyKey);
        var definition = this._configuration.Items.Single(item => item.Group == currency.Group && item.Number == currency.Number);
        return this.AddAsync(player, definition, item => (item.Level, item.Durability) = (currency.Level, pieces));
    }

    private Task<Item> AddSwordAsync(Player player)
    {
        var definition = this._configuration.Items.First(item => item is { Group: 0, Width: 1 } && item.PossibleItemOptions.Any());
        return this.AddAsync(player, definition, item =>
        {
            (item.Level, item.Durability, item.HasSkill) = (7, definition.Durability, true);
            var link = player.PersistenceContext.CreateNew<ItemOptionLink>();
            link.ItemOption = definition.PossibleItemOptions.First().PossibleOptions.First();
            item.ItemOptions.Add(link);
        });
    }

    /// <summary>
    /// The same as a picked up drop: it's in the persistence context of the player, but not yet in the database.
    /// </summary>
    private async Task<Item> AddAsync(Player player, ItemDefinition definition, Action<Item> configure)
    {
        var item = player.PersistenceContext.CreateNew<Item>();
        item.Definition = definition;
        configure(item);
        Assert.That(await player.Inventory!.AddItemAsync(item).ConfigureAwait(false), Is.True);
        this._createdItems++;
        return item;
    }

    private GameContext CreateGame()
    {
        var mapInitializer = new MapInitializer(this._configuration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var plugInManager = GameContextTestHelper.CreatePlugInManager(
            new PlugInConfiguration { TypeId = typeof(GlobalMarketPlugIn).GUID, IsActive = true, CustomConfiguration = $$"""{"MaximumListings":{{MaximumListings}},"DeliveryInterval":"1.00:00:00"}""" },
            new PlugInConfiguration { TypeId = typeof(StartingInventoryExtensionsPlugIn).GUID, IsActive = false });
        var game = new GameContext(this._configuration, this._faults, mapInitializer, NullLoggerFactory.Instance, plugInManager, NullDropGenerator.Instance, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = game.PlugInManager;
        mapInitializer.PathFinderPool = game.PathFinderPool;
        return game;
    }

    private async Task LeaveAsync(Player player)
    {
        this._players.Remove(player);
        await player.DisconnectAsync().ConfigureAwait(false);
        await player.DisposeAsync().ConfigureAwait(false);
    }

    private async Task<Player> EnterAgainAsync(Player player)
    {
        var name = this._loginNames[player];
        if (this._players.Contains(player))
        {
            await this.LeaveAsync(player).ConfigureAwait(false);
        }

        return await this.EnterAsync(name).ConfigureAwait(false);
    }

    private async Task<Player> CreatePlayerAsync()
    {
        var name = $"mkt{Interlocked.Increment(ref _lastAccount):0000}";
        using (var context = this._contextProvider.CreateNewPlayerContext(this._configuration))
        {
            var account = context.CreateNew<Account>();
            account.LoginName = name;
            account.PasswordHash = "none";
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
            account.Characters.Add(character);
            Assert.That(await context.SaveChangesAsync().ConfigureAwait(false), Is.True);
        }

        return await this.EnterAsync(name).ConfigureAwait(false);
    }

    private async Task<Player> EnterAsync(string loginName)
    {
        var player = new LoginTestPlayer(this._game);
        this._players.Add(player);
        this._loginNames[player] = loginName;
        player.Account = await player.PersistenceContext.GetAccountByLoginNameAsync(loginName).ConfigureAwait(false);
        await this._game.AddPlayerAsync(player).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.Authenticated).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.CharacterSelection).ConfigureAwait(false);
        await player.SetSelectedCharacterAsync(player.Account!.Characters.Single()).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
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
