// <copyright file="GlobalMarketWindowTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.GlobalMarket;
using MUnique.OpenMU.GameLogic.Views.GlobalMarket;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests what the window of the global market in the game client gets.
/// </summary>
[TestFixture]
public class GlobalMarketWindowTest
{
    private const int PageSize = 2;

    private static readonly IReadOnlyDictionary<string, int> Price = new Dictionary<string, int> { ["14-13-0"] = 3 };

    private readonly ItemDefinition _bless = new Persistence.BasicModel.ItemDefinition { Name = "Jewel of Bless", Number = 13, Group = 14, Width = 1, Height = 1, Durability = 1, IsTradable = true, IsPersonalStoreSellable = true };
    private readonly ItemDefinition _sword = new Persistence.BasicModel.ItemDefinition { Name = "Kris", Number = 0, Group = 0, Width = 1, Height = 1, Durability = 20, IsTradable = true, IsPersonalStoreSellable = true };
    private readonly ItemDefinition _shield = new Persistence.BasicModel.ItemDefinition { Name = "Buckler", Number = 4, Group = 6, Width = 1, Height = 1, Durability = 20, IsTradable = true, IsPersonalStoreSellable = true };

    private IGameContext _game = null!;
    private Player _seller = null!;
    private Player _buyer = null!;
    private MarketWindowPage? _page;
    private IReadOnlyList<MarketWindowListing>? _ownListings;
    private IReadOnlyList<MarketTraderItem>? _sellableItems;
    private (MarketAction Action, MarketActionResult Result)? _result;

    /// <summary>
    /// Sets up a game with an open market and two players.
    /// </summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._game = GameContextTestHelper.CreateGameContext([new PlugInConfiguration { TypeId = typeof(GlobalMarketPlugIn).GUID, IsActive = true }]);
        foreach (var definition in new[] { this._bless, this._sword, this._shield })
        {
            this._game.Configuration.Items.Add(definition);
        }

        this._seller = await this.CreatePlayerAsync("Merchant").ConfigureAwait(false);
        this._buyer = await this.CreatePlayerAsync("Customer").ConfigureAwait(false);
    }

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
    /// An item which wasn't sold in time isn't shown to the buyers anymore. The seller sees it until it's back in the inventory.
    /// </summary>
    [Test]
    public async Task ExpiredItemIsHiddenAsync()
    {
        await this.SellAsync(await this.AddAsync(this._seller, this._sword).ConfigureAwait(false)).ConfigureAwait(false);
        using (var context = this._game.PersistenceContextProvider.CreateNewPlayerContext(this._game.Configuration))
        {
            (await context.GetMarketListingsOnSaleAsync(1).ConfigureAwait(false)).Single().CreatedAt = DateTime.UtcNow.AddDays(-1);
        }

        await GlobalMarketWindow.ShowPageAsync(this._buyer, new MarketFilter(), 0, PageSize).ConfigureAwait(false);
        await GlobalMarketWindow.ShowOwnAsync(this._seller).ConfigureAwait(false);

        Assert.That(this._page!.Listings, Is.Empty);
        Assert.That(this._page.ItemsPerCategory, Is.All.Zero);
        Assert.That(this._ownListings, Has.Count.EqualTo(1));
    }

    /// <summary>
    /// The pages have all found items, with the number of each category. After the last page, there's no other one.
    /// </summary>
    [Test]
    public async Task ItemsAreOnPagesAsync()
    {
        foreach (var definition in new[] { this._sword, this._sword, this._shield })
        {
            await this.SellAsync(await this.AddAsync(this._seller, definition).ConfigureAwait(false)).ConfigureAwait(false);
        }

        await GlobalMarketWindow.ShowPageAsync(this._buyer, new MarketFilter(), 0, PageSize).ConfigureAwait(false);
        var first = this._page!;
        await GlobalMarketWindow.ShowPageAsync(this._buyer, new MarketFilter(), 7, PageSize).ConfigureAwait(false);
        var last = this._page!;
        await GlobalMarketWindow.ShowPageAsync(this._buyer, new MarketFilter(MarketItemCategory.Shields), 0, PageSize).ConfigureAwait(false);
        var shields = this._page!;

        Assert.That((first.Number, first.Count, first.Listings.Count), Is.EqualTo((0, 2, 2)));
        Assert.That((last.Number, last.Count, last.Listings.Count), Is.EqualTo((1, 2, 1)));
        Assert.That(first.Listings.Concat(last.Listings).Select(listing => listing.Id).Distinct().Count(), Is.EqualTo(3));
        Assert.That(first.ItemsPerCategory, Is.EqualTo(new[] { 3, 2, 1, 0, 0, 0 }));
        Assert.That(shields.Listings.Single().Item.Definition, Is.SameAs(this._shield));
        Assert.That(shields.ItemsPerCategory, Is.EqualTo(first.ItemsPerCategory));
    }

    /// <summary>
    /// Only the seller sees that it's the own item.
    /// </summary>
    [Test]
    public async Task OwnItemIsMarkedAsync()
    {
        await this.SellAsync(await this.AddAsync(this._seller, this._sword).ConfigureAwait(false)).ConfigureAwait(false);

        await GlobalMarketWindow.ShowPageAsync(this._seller, new MarketFilter(), 0, PageSize).ConfigureAwait(false);
        var ofSeller = this._page!.Listings.Single();
        await GlobalMarketWindow.ShowPageAsync(this._buyer, new MarketFilter(), 0, PageSize).ConfigureAwait(false);
        var ofBuyer = this._page!.Listings.Single();

        Assert.That((ofSeller.IsOwn, ofBuyer.IsOwn), Is.EqualTo((true, false)));
        Assert.That(ofBuyer.CharacterName, Is.EqualTo("Merchant"));
        Assert.That(ofBuyer.Price.ToString(), Is.EqualTo("14-13-0:3"));
    }

    /// <summary>
    /// The whole way of an item: it's sold, disappears at once from the market and its payment waits for the seller.
    /// </summary>
    [Test]
    public async Task ItemIsSoldAndPaidAsync()
    {
        var item = await this.AddAsync(this._seller, this._sword, level: 9).ConfigureAwait(false);
        await GlobalMarketWindow.ShowOwnAsync(this._seller).ConfigureAwait(false);
        var sellable = this._sellableItems!.Single();
        Assert.That(sellable.Slot, Is.EqualTo(item.ItemSlot));

        await GlobalMarketWindow.SellAsync(this._seller, sellable.Id, sellable.Version, Price).ConfigureAwait(false);
        Assert.That(this._result, Is.EqualTo((MarketAction.Sell, MarketActionResult.Success)));
        Assert.That(this._sellableItems, Is.Empty);
        Assert.That(this._ownListings!.Single(), Has.Property(nameof(MarketWindowListing.IsSold)).False.And.Property(nameof(MarketWindowListing.IsOwn)).True);

        // The page is remembered for some seconds, but not after a change.
        await GlobalMarketWindow.ShowPageAsync(this._buyer, new MarketFilter(), 0, PageSize).ConfigureAwait(false);
        var listing = this._page!.Listings.Single();
        await GlobalMarketWindow.BuyAsync(this._buyer, listing.Id).ConfigureAwait(false);
        Assert.That(this._result, Is.EqualTo((MarketAction.Buy, MarketActionResult.LackOfCurrency)));

        for (var i = 0; i < Price.Values.Single(); i++)
        {
            await this.AddAsync(this._buyer, this._bless).ConfigureAwait(false);
        }

        await GlobalMarketWindow.BuyAsync(this._buyer, listing.Id).ConfigureAwait(false);
        Assert.That(this._result, Is.EqualTo((MarketAction.Buy, MarketActionResult.Success)));
        await GlobalMarketWindow.ShowPageAsync(this._buyer, new MarketFilter(), 0, PageSize).ConfigureAwait(false);
        Assert.That(this._page!.Listings, Is.Empty);

        await GlobalMarketWindow.ShowOwnAsync(this._seller).ConfigureAwait(false);
        var sold = this._ownListings!.Single();
        Assert.That((sold.IsSold, sold.CharacterName, sold.Item.Level), Is.EqualTo((true, "Customer", (byte)9)));
        Assert.That(sold.Item.Definition, Is.SameAs(this._sword));

        await GlobalMarketWindow.TakeAsync(this._seller, sold.Id).ConfigureAwait(false);
        Assert.That(this._result, Is.EqualTo((MarketAction.Take, MarketActionResult.Success)));
        Assert.That(this._ownListings, Is.Empty);
        Assert.That(this._seller.Inventory!.Items.Count(i => i.Definition == this._bless), Is.EqualTo(3));
    }

    /// <summary>
    /// A closed market shows no items, but the seller still gets the own ones back.
    /// </summary>
    [Test]
    public async Task MarketIsClosedAsync()
    {
        await this.SellAsync(await this.AddAsync(this._seller, this._sword).ConfigureAwait(false)).ConfigureAwait(false);
        this._game.PlugInManager.DeactivatePlugIn<GlobalMarketPlugIn>();

        await GlobalMarketWindow.ShowPageAsync(this._seller, new MarketFilter(), 0, PageSize).ConfigureAwait(false);
        Assert.That(this._page!.Configuration, Is.Null);
        Assert.That(this._page.Listings, Is.Empty);

        await GlobalMarketWindow.ShowOwnAsync(this._seller).ConfigureAwait(false);
        await GlobalMarketWindow.TakeAsync(this._seller, this._ownListings!.Single().Id).ConfigureAwait(false);
        Assert.That(this._result, Is.EqualTo((MarketAction.Take, MarketActionResult.Success)));
    }

    private async Task SellAsync(Item item)
        => Assert.That(await GlobalMarketActions.SellAsync(this._seller, item.GetId(), MarketItemDescription.Create(item).GetVersion(), Price).ConfigureAwait(false), Is.EqualTo(MarketActionResult.Success));

    private async Task<Item> AddAsync(Player player, ItemDefinition definition, byte level = 0)
    {
        var item = player.PersistenceContext.CreateNew<Item>();
        (item.Definition, item.Level, item.Durability) = (definition, level, definition.Durability);
        Assert.That(await player.Inventory!.AddItemAsync(item).ConfigureAwait(false), Is.True);
        return item;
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

        var view = Mock.Get(player.ViewPlugIns.GetPlugIn<IGlobalMarketViewPlugIn>()!);
        view.Setup(v => v.ShowPageAsync(It.IsAny<MarketWindowPage>())).Callback((MarketWindowPage page) => this._page = page);
        view.Setup(v => v.ShowOwnListingsAsync(It.IsAny<IReadOnlyList<MarketWindowListing>>())).Callback((IReadOnlyList<MarketWindowListing> listings) => this._ownListings = listings);
        view.Setup(v => v.ShowSellableItemsAsync(It.IsAny<IReadOnlyList<MarketTraderItem>>())).Callback((IReadOnlyList<MarketTraderItem> items) => this._sellableItems = items);
        view.Setup(v => v.ShowResultAsync(It.IsAny<MarketAction>(), It.IsAny<MarketActionResult>())).Callback((MarketAction action, MarketActionResult result) => this._result = (action, result));
        return player;
    }
}
