// <copyright file="GlobalMarketTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.GlobalMarket;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.TradeLog;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.Inventory;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests the rules of the global market. That nothing gets lost in the database is tested by <see cref="GlobalMarketPostgreSqlTest"/>.
/// </summary>
[TestFixture]
public class GlobalMarketTest
{
    private const string Bless = "14-13-0";
    private const string Medal = "14-11-5";

    private readonly ItemDefinition _bless = new Persistence.BasicModel.ItemDefinition { Name = "Jewel of Bless", Number = 13, Group = 14, Width = 1, Height = 1, Durability = 1, IsTradable = true, IsPersonalStoreSellable = true };
    private readonly ItemDefinition _blessBundle = new Persistence.BasicModel.ItemDefinition { Name = "Bless (bundle)", Number = 30, Group = 12, Width = 1, Height = 1, Durability = 1, IsTradable = true, IsPersonalStoreSellable = true };
    private readonly ItemDefinition _medal = new Persistence.BasicModel.ItemDefinition { Name = "Silver Medal", Number = 11, Group = 14, Width = 1, Height = 1, Durability = 1, IsTradable = true, IsPersonalStoreSellable = true };
    private readonly ItemDefinition _sword = new Persistence.BasicModel.ItemDefinition { Name = "Kris", Number = 0, Group = 0, Width = 1, Height = 2, Durability = 20, IsTradable = true, IsPersonalStoreSellable = true };

    private IGameContext _game = null!;
    private Player _seller = null!;
    private Player _buyer = null!;

    /// <summary>
    /// Sets up a game with an open market and two players.
    /// </summary>
    [SetUp]
    public async Task SetUpAsync() => await this.CreateGameAsync().ConfigureAwait(false);

    /// <summary>
    /// Disposes the players and the game.
    /// </summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        await this._seller.DisposeAsync().ConfigureAwait(false);
        await this._buyer.DisposeAsync().ConfigureAwait(false);
        await ((GameContext)this._game).DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// A price keeps its amounts when it's written and read again, in any language.
    /// </summary>
    [Test]
    [SetCulture("ka-GE")]
    public void PriceIsWrittenAndRead()
    {
        var price = MarketPrice.TryCreate(new Dictionary<string, int> { [Medal] = 12, [Bless] = 3, ["14-14-0"] = 0 }, 255);

        Assert.That(price!.ToString(), Is.EqualTo("14-13-0:3;14-11-5:12"));
        Assert.That(MarketPrice.TryParse(price.ToString())!.Parts, Is.EqualTo(price.Parts));
    }

    /// <summary>
    /// Prices which can't be paid aren't accepted.
    /// </summary>
    /// <param name="currency">The key of the currency.</param>
    /// <param name="amount">The amount.</param>
    [TestCase(Bless, 0)]
    [TestCase(Bless, -1)]
    [TestCase(Bless, 256)]
    [TestCase("14-22-0", 1)]
    [TestCase("zen", 1)]
    [TestCase("", 1)]
    public async Task PriceIsNotValidAsync(string currency, int amount)
    {
        var item = await this.AddAsync(this._seller, this._sword).ConfigureAwait(false);

        Assert.That(await SellAsync(this._seller, item, (currency, amount)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.InvalidPrice));
        Assert.That(this._seller.Inventory!.Items, Does.Contain(item));
    }

    /// <summary>
    /// Texts which aren't a price don't get one.
    /// </summary>
    /// <param name="text">The text.</param>
    [TestCase("")]
    [TestCase("14-13-0")]
    [TestCase("14-13-0:")]
    [TestCase("14-13-0:x")]
    [TestCase("14-13-0:1;14-13-0:2")]
    [TestCase("14-13-0:1;")]
    public void TextIsNoPrice(string text) => Assert.That(MarketPrice.TryParse(text), Is.Null);

    /// <summary>
    /// The buyer gets the item and the seller the payment, which comes by itself.
    /// </summary>
    [Test]
    public async Task ItemIsSoldAsync()
    {
        var item = await this.AddAsync(this._seller, this._sword, level: 9).ConfigureAwait(false);
        var bundle = await this.AddAsync(this._buyer, this._blessBundle).ConfigureAwait(false);
        var single = await this.AddAsync(this._buyer, this._bless).ConfigureAwait(false);
        var rest = await this.AddAsync(this._buyer, this._bless).ConfigureAwait(false);
        Assert.That(await SellAsync(this._seller, item, (Bless, 11)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
        Assert.That(this._seller.Inventory!.Items, Is.Empty);

        Assert.That(await GlobalMarketActions.BuyAsync(this._buyer, await this.GetListingIdAsync().ConfigureAwait(false)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));

        Assert.That(this._buyer.Inventory!.Items, Is.EquivalentTo(new[] { item, rest }));
        await GlobalMarketPlugIn.GetActive(this._game)!.ExecuteTaskAsync((GameContext)this._game).ConfigureAwait(false);
        Assert.That(this._seller.Inventory.Items, Is.EquivalentTo(new[] { bundle, single }));
    }

    /// <summary>
    /// Jewels are never split, but they can be part of a bundle, for which there's no change.
    /// </summary>
    [Test]
    public async Task BundleIsNotSplitAsync()
    {
        await SellAsync(this._seller, await this.AddAsync(this._seller, this._sword).ConfigureAwait(false), (Bless, 5)).ConfigureAwait(false);
        var listingId = await this.GetListingIdAsync().ConfigureAwait(false);
        Assert.That(await GlobalMarketActions.BuyAsync(this._buyer, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.LackOfCurrency));

        var bundle = await this.AddAsync(this._buyer, this._blessBundle).ConfigureAwait(false);

        Assert.That(await GlobalMarketActions.BuyAsync(this._buyer, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.ExactAmountNeeded));
        Assert.That(this._buyer.Inventory!.Items, Is.EqualTo(new[] { bundle }));
    }

    /// <summary>
    /// A price in jewels is paid with a bundle and a part of a stack. The rest of the stack stays.
    /// </summary>
    [Test]
    public async Task PartOfJewelStackPaysAsync()
    {
        await SellAsync(this._seller, await this.AddAsync(this._seller, this._sword).ConfigureAwait(false), (Bless, 13)).ConfigureAwait(false);
        await this.AddAsync(this._buyer, this._blessBundle).ConfigureAwait(false);
        var stack = await this.AddAsync(this._buyer, this._bless).ConfigureAwait(false);
        stack.Durability = 9;

        Assert.That(await GlobalMarketActions.BuyAsync(this._buyer, await this.GetListingIdAsync().ConfigureAwait(false)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
        await this.DeliverAsync().ConfigureAwait(false);

        Assert.That(stack.Durability, Is.EqualTo(6));
        Assert.That(this._buyer.Inventory!.Items.Select(item => item.Definition), Is.EquivalentTo(new[] { this._bless, this._sword }));
        Assert.That(this._seller.Inventory!.Items.Select(item => (item.Definition, item.Durability)), Is.EquivalentTo(new[] { (this._blessBundle, 1.0), (this._bless, 3.0) }));
    }

    /// <summary>
    /// Equipped items and items in the personal store aren't sold and don't pay for anything.
    /// </summary>
    /// <param name="isInStore">If set to <c>true</c>, it's in the personal store; otherwise, it's equipped.</param>
    [Test]
    public async Task ItemOutsideOfInventoryIsNotUsedAsync([Values] bool isInStore)
    {
        var item = this._seller.PersistenceContext.CreateNew<Item>();
        (item.Definition, item.Durability) = (this._bless, 1);
        var (storage, slot) = isInStore ? (this._seller.ShopStorage!, InventoryConstants.FirstStoreItemSlotIndex) : ((IStorage)this._seller.Inventory!, (byte)0);
        Assert.That(await storage.AddItemAsync(slot, item).ConfigureAwait(false), Is.True);

        Assert.That(await SellAsync(this._seller, item, (Bless, 1)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.ItemNotAvailable));
        Assert.That(await GlobalMarketActions.GetSellableItemsAsync(this._seller).ConfigureAwait(false), Is.Empty);
        Assert.That(MarketPayment.Select(this._seller, MarketPrice.TryParse("14-13-0:1")!).Result, Is.EqualTo(MarketActionResult.LackOfCurrency));
    }

    /// <summary>
    /// Items which can't be traded or sold in a personal store aren't sold on the market either.
    /// </summary>
    /// <param name="isTradable">A value indicating whether the item can be traded.</param>
    /// <param name="isSellable">A value indicating whether the item can be sold in a personal store.</param>
    /// <param name="isBound">A value indicating whether the item is bound to its character.</param>
    [TestCase(false, true, false)]
    [TestCase(true, false, false)]
    [TestCase(true, true, true)]
    public async Task BoundItemIsNotSoldAsync(bool isTradable, bool isSellable, bool isBound)
    {
        var definition = new Persistence.BasicModel.ItemDefinition { Name = "Bound", Number = 5, Width = 1, Height = 1, Durability = 1, IsTradable = isTradable, IsPersonalStoreSellable = isSellable, IsBoundToCharacter = isBound };
        var item = await this.AddAsync(this._seller, definition).ConfigureAwait(false);

        Assert.That(await SellAsync(this._seller, item, (Bless, 1)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.ItemNotAvailable));
        Assert.That(await GlobalMarketActions.GetSellableItemsAsync(this._seller).ConfigureAwait(false), Is.Empty);
    }

    /// <summary>
    /// Healing and mana potions are neither offered nor sold, but other items of their group are.
    /// </summary>
    /// <param name="number">The number of the item in the group of the potions.</param>
    /// <param name="isSellable">If set to <c>true</c>, the item can be sold.</param>
    [TestCase(0, false)]
    [TestCase(1, false)]
    [TestCase(2, false)]
    [TestCase(3, false)]
    [TestCase(4, false)]
    [TestCase(5, false)]
    [TestCase(6, false)]
    [TestCase(7, true)]
    [TestCase(9, true)]
    public async Task HealingAndManaPotionsAreNotSoldAsync(short number, bool isSellable)
    {
        var definition = new Persistence.BasicModel.ItemDefinition { Name = "Potion", Group = 14, Number = number, Width = 1, Height = 1, Durability = 3, IsTradable = true, IsPersonalStoreSellable = true };
        this._game.Configuration.Items.Add(definition);
        var potion = await this.AddAsync(this._seller, definition).ConfigureAwait(false);

        Assert.That(await GlobalMarketActions.GetSellableItemsAsync(this._seller).ConfigureAwait(false), Has.Count.EqualTo(isSellable ? 1 : 0));
        Assert.That(
            await SellAsync(this._seller, potion, (Bless, 1)).ConfigureAwait(false),
            Is.EqualTo(isSellable ? MarketActionResult.Success : MarketActionResult.ItemNotAvailable));
        Assert.That(this._seller.Inventory!.Items.Contains(potion), Is.EqualTo(!isSellable));
    }

    /// <summary>
    /// An item which a plugin keeps in the inventory, e.g. the lent weapon of a hero, isn't sold.
    /// </summary>
    [Test]
    public async Task LentItemIsNotSoldAsync()
    {
        var item = await this.AddAsync(this._seller, this._sword).ConfigureAwait(false);
        var bless = await this.AddAsync(this._seller, this._bless).ConfigureAwait(false);
        this._game.PlugInManager.RegisterPlugInAtPlugInPoint<IItemMovingPlugIn>(new KeepInInventoryPlugIn(item));

        Assert.That(await SellAsync(this._seller, item, (Bless, 1)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.ItemNotAvailable));
        Assert.That((await GlobalMarketActions.GetSellableItemsAsync(this._seller).ConfigureAwait(false)).Single().Id, Is.EqualTo(bless.GetId()));
    }

    /// <summary>
    /// An item which changed since the player saw it on the website isn't sold.
    /// </summary>
    [Test]
    public async Task ChangedItemIsNotSoldAsync()
    {
        var item = await this.AddAsync(this._seller, this._sword, level: 6).ConfigureAwait(false);
        var version = (await GlobalMarketActions.GetSellableItemsAsync(this._seller).ConfigureAwait(false)).Single().Version;
        item.Level = 9;

        Assert.That(await GlobalMarketActions.SellAsync(this._seller, item.GetId(), version, new Dictionary<string, int> { [Bless] = 1 }).ConfigureAwait(false), Is.EqualTo(MarketActionResult.ItemNotAvailable));
        Assert.That(this._seller.Inventory!.Items, Does.Contain(item));
    }

    /// <summary>
    /// Nobody buys the own item, or takes an item of someone else off the market.
    /// </summary>
    [Test]
    public async Task ListingsBelongToSellerAsync()
    {
        await this.AddAsync(this._seller, this._bless).ConfigureAwait(false);
        await SellAsync(this._seller, await this.AddAsync(this._seller, this._sword).ConfigureAwait(false), (Bless, 1)).ConfigureAwait(false);
        var listingId = await this.GetListingIdAsync().ConfigureAwait(false);

        Assert.That(await GlobalMarketActions.BuyAsync(this._seller, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.OwnListing));
        Assert.That(await GlobalMarketActions.TakeAsync(this._buyer, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.ListingNotAvailable));
        Assert.That(await GlobalMarketActions.TakeAsync(this._buyer, Guid.NewGuid()).ConfigureAwait(false), Is.EqualTo(MarketActionResult.ListingNotAvailable));
        Assert.That(await GlobalMarketActions.TakeAsync(this._seller, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
    }

    /// <summary>
    /// Nothing moves while a player trades or uses the chaos machine, because these have their own copy of the inventory.
    /// </summary>
    [Test]
    public async Task BusyPlayerCantUseMarketAsync()
    {
        var item = await this.AddAsync(this._seller, this._sword).ConfigureAwait(false);
        await this._seller.PlayerState.TryAdvanceToAsync(PlayerState.NpcDialogOpened).ConfigureAwait(false);

        Assert.That(await SellAsync(this._seller, item, (Bless, 1)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Busy));

        await this._seller.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        this._seller.BackupInventory = new BackupItemStorage(this._seller.SelectedCharacter!.Inventory!);
        Assert.That(await SellAsync(this._seller, item, (Bless, 1)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Busy));
    }

    /// <summary>
    /// Nobody gets a better item from the market during a match of the Olympiad. A usual duel has no such rule.
    /// </summary>
    /// <param name="isOlympiad">A value indicating whether it's a match of the Olympiad.</param>
    /// <param name="expected">The expected result.</param>
    [TestCase(true, MarketActionResult.Busy)]
    [TestCase(false, MarketActionResult.Success)]
    public async Task MarketIsClosedInOlympiadMatchAsync(bool isOlympiad, MarketActionResult expected)
    {
        await SellAsync(this._seller, await this.AddAsync(this._seller, this._sword).ConfigureAwait(false), (Bless, 1)).ConfigureAwait(false);
        await this.AddAsync(this._buyer, this._bless).ConfigureAwait(false);
        this._buyer.DuelRoom = new DuelRoom(new Persistence.BasicModel.DuelArea(), this._seller, this._buyer) { RestrictAssistance = isOlympiad };
        try
        {
            Assert.That(await GlobalMarketActions.BuyAsync(this._buyer, await this.GetListingIdAsync().ConfigureAwait(false)).ConfigureAwait(false), Is.EqualTo(expected));
        }
        finally
        {
            this._buyer.DuelRoom = null;
        }
    }

    /// <summary>
    /// When the market gets closed, players still get their items back.
    /// </summary>
    [Test]
    public async Task ItemIsTakenBackFromClosedMarketAsync()
    {
        var item = await this.AddAsync(this._seller, this._sword).ConfigureAwait(false);
        await SellAsync(this._seller, item, (Bless, 1)).ConfigureAwait(false);
        var listingId = await this.GetListingIdAsync().ConfigureAwait(false);
        this._game.PlugInManager.DeactivatePlugIn(typeof(GlobalMarketPlugIn));

        Assert.That(await SellAsync(this._buyer, await this.AddAsync(this._buyer, this._bless).ConfigureAwait(false), (Bless, 1)).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Closed));
        Assert.That(await GlobalMarketActions.BuyAsync(this._buyer, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Closed));
        Assert.That(await GlobalMarketActions.TakeAsync(this._seller, listingId).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
        Assert.That(this._seller.Inventory!.Items, Is.EqualTo(new[] { item }));
    }

    /// <summary>
    /// One of five medals is sold, and the others stay in the inventory.
    /// </summary>
    [Test]
    public async Task PartOfStackIsSoldAsync()
    {
        var medals = await this.AddMedalsAsync(5).ConfigureAwait(false);
        await this.AddAsync(this._buyer, this._bless).ConfigureAwait(false);

        Assert.That(await SellAsync(this._seller, medals, (Bless, 1), 1).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));

        Assert.That(this._seller.Inventory!.Items, Is.EqualTo(new[] { medals }));
        Assert.That(medals.Durability, Is.EqualTo(4));
        Mock.Get(this._seller.ViewPlugIns.GetPlugIn<IItemDurabilityChangedPlugIn>()!).Verify(v => v.ItemDurabilityChangedAsync(medals, false), Times.Once);
        var listing = await this.GetListingAsync().ConfigureAwait(false);
        Assert.That(MarketItemDescription.FromJson(listing.ItemDescription)!.Pieces, Is.EqualTo(1));

        Assert.That(await GlobalMarketActions.BuyAsync(this._buyer, listing.GetId()).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));
        var bought = this._buyer.Inventory!.Items.Single();
        Assert.That((bought.Definition, bought.Level, bought.Durability), Is.EqualTo((this._medal, (byte)5, 1.0)));
    }

    /// <summary>
    /// Pieces which don't exist can't be sold. All pieces of a stack are the whole item.
    /// </summary>
    /// <param name="pieces">The number of pieces.</param>
    /// <param name="expected">The expected result.</param>
    [TestCase(-1, MarketActionResult.ItemNotAvailable)]
    [TestCase(0, MarketActionResult.ItemNotAvailable)]
    [TestCase(5, MarketActionResult.Success)]
    [TestCase(6, MarketActionResult.ItemNotAvailable)]
    public async Task NumberOfPiecesIsCheckedAsync(int pieces, MarketActionResult expected)
    {
        var medals = await this.AddMedalsAsync(5).ConfigureAwait(false);

        Assert.That(await SellAsync(this._seller, medals, (Bless, 1), pieces).ConfigureAwait(false), Is.EqualTo(expected));

        Assert.That(medals.Durability, Is.EqualTo(5));
        Assert.That(this._seller.Inventory!.Items.Contains(medals), Is.EqualTo(expected != MarketActionResult.Success));
    }

    /// <summary>
    /// The durability of a sword isn't a number of pieces.
    /// </summary>
    [Test]
    public async Task SwordHasNoPiecesAsync()
    {
        var definition = new Persistence.BasicModel.ItemDefinition { Name = "Kris", Width = 1, Height = 2, Durability = 20, ItemSlot = new Persistence.BasicModel.ItemSlotType(), IsTradable = true, IsPersonalStoreSellable = true };
        var sword = await this.AddAsync(this._seller, definition).ConfigureAwait(false);

        Assert.That(await SellAsync(this._seller, sword, (Bless, 1), 1).ConfigureAwait(false), Is.EqualTo(MarketActionResult.ItemNotAvailable));
        Assert.That(sword.Durability, Is.EqualTo(20));
    }

    /// <summary>
    /// An item which wasn't sold within a day can't be bought anymore, and goes back to its seller by itself.
    /// </summary>
    /// <param name="hours">The number of hours since the item is on sale.</param>
    /// <param name="isExpired">If set to <c>true</c>, the item goes back.</param>
    [TestCase(23.9, false)]
    [TestCase(24, true)]
    public async Task ItemGoesBackAfterOneDayAsync(double hours, bool isExpired)
    {
        var item = await this.AddAsync(this._seller, this._sword).ConfigureAwait(false);
        await SellAsync(this._seller, item, (Bless, 1)).ConfigureAwait(false);
        await this.AddAsync(this._buyer, this._bless).ConfigureAwait(false);
        var listing = await this.GetListingAsync().ConfigureAwait(false);
        listing.CreatedAt = DateTime.UtcNow.AddHours(-hours);

        await this.DeliverAsync().ConfigureAwait(false);

        Assert.That(this._seller.Inventory!.Items.Contains(item), Is.EqualTo(isExpired));
        this.VerifyMessages("not sold in time and is back", isExpired ? 1 : 0);
        Assert.That(await GlobalMarketActions.BuyAsync(this._buyer, listing.GetId()).ConfigureAwait(false), Is.EqualTo(isExpired ? MarketActionResult.ListingNotAvailable : MarketActionResult.Success));
    }

    /// <summary>
    /// Until the seller comes back to the game, nobody can buy the item. It waits as long as the inventory is full.
    /// </summary>
    [Test]
    public async Task ExpiredItemWaitsForSpaceAsync()
    {
        var item = await this.AddAsync(this._seller, this._sword).ConfigureAwait(false);
        await SellAsync(this._seller, item, (Bless, 1)).ConfigureAwait(false);
        await this.AddAsync(this._buyer, this._bless).ConfigureAwait(false);
        var listing = await this.GetListingAsync().ConfigureAwait(false);
        listing.CreatedAt = DateTime.UtcNow.AddDays(-3);
        var fill = new List<Item>();
        while (this._seller.Inventory!.FreeSlots.Any())
        {
            fill.Add(await this.AddAsync(this._seller, this._bless).ConfigureAwait(false));
        }

        Assert.That(await GlobalMarketActions.BuyAsync(this._buyer, listing.GetId()).ConfigureAwait(false), Is.EqualTo(MarketActionResult.ListingNotAvailable));
        await this.DeliverAsync().ConfigureAwait(false);
        await this.DeliverAsync().ConfigureAwait(false);
        this.VerifyMessages("It waits on the market until there is space", 1);
        Assert.That((await this.GetListingAsync().ConfigureAwait(false)).GetId(), Is.EqualTo(listing.GetId()));

        foreach (var jewel in fill)
        {
            await this._seller.Inventory.RemoveItemAsync(jewel).ConfigureAwait(false);
        }

        await this.DeliverAsync().ConfigureAwait(false);
        Assert.That(this._seller.Inventory.Items, Is.EqualTo(new[] { item }));
    }

    /// <summary>
    /// The configuration of a server which was saved before there was a limit gets the limit of one day, and zero switches it off.
    /// </summary>
    [Test]
    public void DurationIsConfigured()
    {
        var listing = new Persistence.BasicModel.MarketListing { CreatedAt = DateTime.UtcNow.AddDays(-30) };
        var saved = System.Text.Json.JsonSerializer.Deserialize<GlobalMarketConfiguration>("""{"MaximumListings":10,"MaximumAmount":255,"DeliveryInterval":"00:00:30"}""")!;

        Assert.That(saved.ListingDuration, Is.EqualTo(TimeSpan.FromDays(1)));
        Assert.That(saved.IsExpired(listing), Is.True);
        Assert.That(new GlobalMarketConfiguration { ListingDuration = TimeSpan.Zero }.IsExpired(listing), Is.False);

        listing.State = MarketListingState.Sold;
        Assert.That(saved.IsExpired(listing), Is.False);
    }

    /// <summary>
    /// An item which is another one at each level has the name which the game client shows, and the level of a ticket isn't left out.
    /// </summary>
    /// <param name="group">The group of the item.</param>
    /// <param name="number">The number of the item.</param>
    /// <param name="level">The level of the item.</param>
    /// <param name="expected">The expected name.</param>
    [TestCase(14, 11, 0, "Box of Luck")]
    [TestCase(14, 11, 5, "Silver Medal")]
    [TestCase(14, 11, 12, "Box of Kundun +5")]
    [TestCase(14, 11, 13, "Configured +13")]
    [TestCase(12, 30, 2, "Bundle of Jewel of Bless x30")]
    [TestCase(14, 19, 7, "Configured +7")]
    [TestCase(14, 13, 0, "Configured")]
    public void NameIsTheOneOfTheGameClient(byte group, short number, byte level, string expected)
    {
        var definition = new Persistence.BasicModel.ItemDefinition { Name = "Configured", Group = group, Number = number, Width = 1, Height = 1, Durability = 1 };

        Assert.That(MarketItemDescription.Create(new Persistence.BasicModel.Item { Definition = definition, Level = level, Durability = 1 }).Name, Is.EqualTo(expected));
    }

    /// <summary>
    /// The description contains what a buyer has to know, and survives the way through the database.
    /// </summary>
    [Test]
    public void ItemIsDescribed()
    {
        var definition = new Persistence.BasicModel.ItemDefinition { Name = "Staff", Number = 5, Group = 5, Width = 1, Height = 3, Durability = 30, ItemSlot = new Persistence.BasicModel.ItemSlotType() };
        definition.QualifiedCharacters.Add(new Persistence.BasicModel.CharacterClass { Number = 0 });
        definition.QualifiedCharacters.Add(new Persistence.BasicModel.CharacterClass { Number = 2 });
        definition.QualifiedCharacters.Add(new Persistence.BasicModel.CharacterClass { Number = 12 });
        var item = new Persistence.BasicModel.Item { Definition = definition, Level = 11, Durability = 29.6, HasSkill = true };
        AddOption(item, ItemOptionTypes.Luck, 0, Stats.CriticalDamageChance, 0.05f, AggregateType.AddRaw);
        AddOption(item, ItemOptionTypes.Option, 1, Stats.WizardryBaseDmg, 8, AggregateType.AddRaw);
        AddOption(item, ItemOptionTypes.Excellent, 3, Stats.WizardryBaseDmgIncrease, 1.02f, AggregateType.Multiplicate);
        AddOption(item, ItemOptionTypes.Excellent, 6, Stats.ExcellentDamageChance, 0.1f, AggregateType.AddRaw);

        var description = MarketItemDescription.FromJson(MarketItemDescription.Create(item).ToJson())!;

        Assert.Multiple(() =>
        {
            Assert.That(description.Name, Is.EqualTo("Staff +11"));
            Assert.That((description.Group, description.Number, description.Level, description.Durability, description.Pieces), Is.EqualTo((5, 5, 11, (int?)29, (int?)null)));
            Assert.That((description.Skill, description.Luck, description.Excellent), Is.EqualTo((true, true, true)));
            Assert.That(description.Options, Is.EqualTo(new[] { new MarketItemOption("wizardryDamage", "+2%"), new MarketItemOption("excellentDamage", "+10%"), new MarketItemOption("wizardryDamage", "+8") }));
            Assert.That(description.Classes, Is.EqualTo(new[] { 0, 3 }));
            Assert.That(description.GetVersion(), Is.EqualTo(MarketItemDescription.Create(item).GetVersion()));
        });
    }

    /// <summary>
    /// The seller of an item sees it with its options, also after it has been sold.
    /// </summary>
    [Test]
    public void ItemIsCreatedFromDescription()
    {
        var item = new Persistence.BasicModel.Item { Level = 9, Durability = 30, HasSkill = true };
        AddOption(item, ItemOptionTypes.Luck, 0, Stats.CriticalDamageChance, 0.05f, AggregateType.AddRaw);
        AddOption(item, ItemOptionTypes.Excellent, 3, Stats.PhysicalBaseDmgIncrease, 1.02f, AggregateType.Multiplicate);
        AddOption(item, ItemOptionTypes.Excellent, 6, Stats.ExcellentDamageChance, 0.1f, AggregateType.AddRaw);
        var levels = new Persistence.BasicModel.IncreasableItemOption { OptionType = ItemOptionTypes.Option };
        foreach (var level in Enumerable.Range(1, 4))
        {
            var boost = new Persistence.BasicModel.PowerUpDefinitionValue { ConstantValue = { Value = level * 4, AggregateType = AggregateType.AddRaw } };
            levels.LevelDependentOptions.Add(new Persistence.BasicModel.ItemOptionOfLevel { Level = level, PowerUpDefinition = new Persistence.BasicModel.PowerUpDefinition { TargetAttribute = Stats.PhysicalBaseDmg, Boost = boost } });
        }

        item.ItemOptions.Add(new Persistence.BasicModel.ItemOptionLink { ItemOption = levels, Level = 3 });
        var sameHarmonyOption = new Persistence.BasicModel.IncreasableItemOption { OptionType = ItemOptionTypes.HarmonyOption, PowerUpDefinition = levels.LevelDependentOptions.Single(o => o.Level == 3).PowerUpDefinition };
        var options = new Persistence.BasicModel.ItemOptionDefinition();
        options.PossibleOptions.Add(sameHarmonyOption);
        item.ItemOptions.ToList().ForEach(link => options.PossibleOptions.Add(link.ItemOption!));
        item.Definition = new Persistence.BasicModel.ItemDefinition { Name = "Blade", Width = 1, Height = 3, Durability = 39, ItemSlot = new Persistence.BasicModel.ItemSlotType() };
        item.Definition.PossibleItemOptions.Add(options);
        var description = MarketItemDescription.Create(item);
        var plain = MarketItemDescription.Create(new Persistence.BasicModel.Item { Definition = item.Definition, Durability = 39 });

        Assert.Multiple(() =>
        {
            Assert.That(MarketItemDescription.Create(description.CreateItem(item.Definition)).ToJson(), Is.EqualTo(description.ToJson()));
            Assert.That(description.CreateItem(item.Definition).ItemOptions.Single(link => link.ItemOption == levels).Level, Is.EqualTo(3));
            Assert.That(plain.CreateItem(item.Definition).ItemOptions, Is.Empty);
        });
    }

    /// <summary>
    /// The options of wings, pendants, magic swords and the Dinorant have a key by which the website knows and filters them.
    /// </summary>
    [Test]
    public void OptionsHaveKeys()
    {
        var item = new Persistence.BasicModel.Item { Definition = new Persistence.BasicModel.ItemDefinition { Name = "Item", ItemSlot = new Persistence.BasicModel.ItemSlotType() } };
        AddOption(item, ItemOptionTypes.Option, 1, Stats.BaseDamageBonus, 16, AggregateType.AddRaw);
        AddOption(item, ItemOptionTypes.Option, 2, Stats.MaximumAbility, 1.03f, AggregateType.Multiplicate);
        AddOption(item, ItemOptionTypes.Option, 3, Stats.DamageReceiveDecrement, 0.95f, AggregateType.Multiplicate);
        AddOption(item, ItemOptionTypes.Wing, 4, Stats.DefenseIgnoreChance, 0.03f, AggregateType.AddRaw);

        Assert.That(MarketItemDescription.Create(item).Options, Is.EquivalentTo(new[]
        {
            new MarketItemOption("damage", "+16"),
            new MarketItemOption("maximumAbility", "+3%"),
            new MarketItemOption("damageReceived", "-5%"),
            new MarketItemOption("ignoreDefense", "+3%"),
        }));
    }

    /// <summary>
    /// The trade log has one line for each sale, with both players, the item and the price.
    /// </summary>
    [Test]
    public async Task SaleIsInTradeLogAsync()
    {
        var item = await this.AddAsync(this._seller, this._sword, level: 9).ConfigureAwait(false);
        var listing = new Persistence.BasicModel.MarketListing { Id = Guid.NewGuid(), AccountId = Guid.NewGuid(), SellerName = "Merchant" };

        var line = TradeLogPlugIn.DescribeSale(new MarketSale(this._buyer, item, listing, MarketPrice.TryParse("14-13-0:3")!), new DateTimeOffset(2026, 12, 28, 13, 5, 0, TimeSpan.FromHours(4)));

        Assert.That(line, Does.StartWith("2026-12-28 13:05:00.000 +04:00 [Market] Merchant (account id " + listing.AccountId));
        Assert.That(line, Does.Contain("Kris").And.Contain("+9").And.Contain($"| {this._buyer.Name} (account").And.Contain("gave 3 x Jewel of Bless").And.EndWith($"listing {listing.Id}"));
    }

    private static void AddOption(Item item, ItemOptionType type, int number, AttributeDefinition attribute, float value, AggregateType aggregateType)
    {
        var boost = new Persistence.BasicModel.PowerUpDefinitionValue { ConstantValue = { Value = value, AggregateType = aggregateType } };
        var option = new Persistence.BasicModel.IncreasableItemOption { OptionType = type, Number = number, PowerUpDefinition = new Persistence.BasicModel.PowerUpDefinition { TargetAttribute = attribute, Boost = boost } };
        item.ItemOptions.Add(new Persistence.BasicModel.ItemOptionLink { ItemOption = option });
    }

    private static Task<MarketActionResult> SellAsync(Player seller, Item item, (string Currency, int Amount) price, int? pieces = null)
        => GlobalMarketActions.SellAsync(seller, item.GetId(), MarketItemDescription.Create(item).GetVersion(), new Dictionary<string, int> { [price.Currency] = price.Amount }, pieces).AsTask();

    private async Task<MarketListing> GetListingAsync()
    {
        using var context = this._game.PersistenceContextProvider.CreateNewPlayerContext(this._game.Configuration);
        return (await context.GetMarketListingsOnSaleAsync(10).ConfigureAwait(false)).Single();
    }

    private async Task<Guid> GetListingIdAsync() => (await this.GetListingAsync().ConfigureAwait(false)).GetId();

    /// <summary>
    /// Delivers at once what the sellers get.
    /// </summary>
    private async Task DeliverAsync()
    {
        var market = GlobalMarketPlugIn.GetActive(this._game)!;
        market.ForceStart();
        await market.ExecuteTaskAsync((GameContext)this._game).ConfigureAwait(false);
    }

    private void VerifyMessages(string text, int count)
        => Mock.Get(this._seller.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!).Verify(v => v.ShowMessageAsync(It.Is<string>(message => message.Contains(text)), It.IsAny<Interfaces.MessageType>()), Times.Exactly(count));

    private async Task<Item> AddMedalsAsync(int pieces)
    {
        var medals = await this.AddAsync(this._seller, this._medal, 5).ConfigureAwait(false);
        medals.Durability = pieces;
        return medals;
    }

    private async Task<Item> AddAsync(Player player, ItemDefinition definition, byte level = 0)
    {
        var item = player.PersistenceContext.CreateNew<Item>();
        (item.Definition, item.Level, item.Durability) = (definition, level, definition.Durability);
        Assert.That(await player.Inventory!.AddItemAsync(item).ConfigureAwait(false), Is.True);
        return item;
    }

    private async Task CreateGameAsync()
    {
        this._game = GameContextTestHelper.CreateGameContext([new PlugInConfiguration { TypeId = typeof(GlobalMarketPlugIn).GUID, IsActive = true }]);
        this._game.Configuration.Items.Add(this._bless);
        this._game.Configuration.Items.Add(this._blessBundle);
        this._game.Configuration.Items.Add(this._medal);
        this._game.Configuration.JewelMixes.Add(new Persistence.BasicModel.JewelMix { Number = 0, SingleJewel = this._bless, MixedJewel = this._blessBundle });
        this._seller = await this.CreatePlayerAsync("Merchant").ConfigureAwait(false);
        this._buyer = await this.CreatePlayerAsync("Customer").ConfigureAwait(false);
    }

    private async Task<Player> CreatePlayerAsync(string name)
    {
        using var context = this._game.PersistenceContextProvider.CreateNewContext();
        var character = PlayerTestHelper.CreateCharacter(this._game);
        character.Name = name;
        character.Inventory = context.CreateNew<ItemStorage>();
        var player = await PlayerTestHelper.CreatePlayerAsync(this._game, character).ConfigureAwait(false);
        player.Account = context.CreateNew<Account>();
        await this._game.AddPlayerAsync(player).ConfigureAwait(false);
        return player;
    }

    /// <summary>
    /// Keeps an item in the inventory, like the Olympiad does it with the weapon of a hero.
    /// </summary>
    /// <param name="keptItem">The item.</param>
    [Guid("B4A2A5C1-6F0B-4C0B-9A3E-0C5C5E7A1D42")]
    [PlugIn]
    private sealed class KeepInInventoryPlugIn(Item keptItem) : IItemMovingPlugIn
    {
        /// <inheritdoc />
        public void ItemMoving(Player player, Item item, Storages targetStorage, int slot, CancelEventArgs eventArgs)
            => eventArgs.Cancel |= item == keptItem && targetStorage != Storages.Inventory;
    }
}
