// <copyright file="GlobalMarketPacketHandlerTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.GlobalMarket;
using MUnique.OpenMU.GameLogic.Views.GlobalMarket;
using MUnique.OpenMU.GameServer.MessageHandler;
using MUnique.OpenMU.GameServer.MessageHandler.GlobalMarket;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Network.Packets.ClientToServer;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests the messages of the global market window from the open source client.
/// </summary>
[TestFixture]
public class GlobalMarketPacketHandlerTest
{
    private IGameContext _game = null!;
    private Player _player = null!;
    private Mock<IGlobalMarketViewPlugIn> _view = null!;

    /// <summary>
    /// Sets up a game with an open market and a player.
    /// </summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._game = GameContextTestHelper.CreateGameContext([new PlugInConfiguration { TypeId = typeof(GlobalMarketPlugIn).GUID, IsActive = true }]);
        using var context = this._game.PersistenceContextProvider.CreateNewContext();
        var character = PlayerTestHelper.CreateCharacter(this._game);
        character.Name = "Merchant";
        character.Inventory = context.CreateNew<ItemStorage>();
        this._player = await PlayerTestHelper.CreatePlayerAsync(this._game, character).ConfigureAwait(false);
        this._player.Account = context.CreateNew<Account>();
        await this._game.AddPlayerAsync(this._player).ConfigureAwait(false);
        this._view = Mock.Get(this._player.ViewPlugIns.GetPlugIn<IGlobalMarketViewPlugIn>()!);
    }

    /// <summary>
    /// Disposes the player and the game.
    /// </summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        await this._player.DisposeAsync().ConfigureAwait(false);
        await ((GameContext)this._game).DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// An item is sold for the amounts of the message, found with its filter and taken back.
    /// </summary>
    [Test]
    public async Task ItemIsSoldFoundAndTakenBackAsync()
    {
        var item = this._player.PersistenceContext.CreateNew<Item>();
        item.Definition = new Persistence.BasicModel.ItemDefinition { Name = "Kris", Width = 1, Height = 1, Durability = 20, ItemSlot = new Persistence.BasicModel.ItemSlotType(), IsTradable = true, IsPersonalStoreSellable = true };
        (item.Level, item.Durability) = (5, 20);
        await this._player.Inventory!.AddItemAsync(item).ConfigureAwait(false);
        MarketWindowPage? page = null;
        this._view.Setup(v => v.ShowPageAsync(It.IsAny<MarketWindowPage>())).Callback((MarketWindowPage shown) => page = shown);

        await this.HandleAsync<MarketSellRequestHandlerPlugIn>(CreateSellRequest(item)).ConfigureAwait(false);
        this._view.Verify(v => v.ShowResultAsync(MarketAction.Sell, MarketActionResult.Success), Times.Once);

        await this.HandleAsync<MarketListRequestHandlerPlugIn>(CreateListRequest(currency: 5, "kri")).ConfigureAwait(false);
        var listing = page!.Listings.Single();
        Assert.That(listing.Price.ToString(), Is.EqualTo(MarketPrice.TryParse("14-14-0:2;14-11-5:200")!.ToString()));

        await this.HandleAsync<MarketListRequestHandlerPlugIn>(CreateListRequest(currency: 1, "kri")).ConfigureAwait(false);
        Assert.That(page.Listings, Is.Empty);

        var take = new byte[MarketTakeRequest.Length];
        listing.Id.TryWriteBytes(new MarketTakeRequest(take).ListingId);
        await this.HandleAsync<MarketTakeRequestHandlerPlugIn>(take).ConfigureAwait(false);
        this._view.Verify(v => v.ShowResultAsync(MarketAction.Take, MarketActionResult.Success), Times.Once);
    }

    /// <summary>
    /// Only the pieces of the message are sold. An older client doesn't send them, and sells the whole stack like before.
    /// </summary>
    /// <param name="length">The length of the message.</param>
    /// <param name="pieces">The number of pieces in the message.</param>
    /// <param name="expectedRest">The number of pieces which stay in the inventory.</param>
    [TestCase(49, 1, 4)]
    [TestCase(49, 0, 0)]
    [TestCase(48, 0, 0)]
    public async Task PiecesAreSoldAsync(int length, byte pieces, int expectedRest)
    {
        var medals = this._player.PersistenceContext.CreateNew<Item>();
        medals.Definition = new Persistence.BasicModel.ItemDefinition { Name = "Silver Medal", Group = 14, Number = 11, Width = 1, Height = 1, Durability = 1, IsTradable = true, IsPersonalStoreSellable = true };
        (medals.Level, medals.Durability) = (5, 5);
        await this._player.Inventory!.AddItemAsync(medals).ConfigureAwait(false);
        var data = CreateSellRequest(medals);
        _ = new MarketSellRequest(data) { Pieces = pieces };

        await this.HandleAsync<MarketSellRequestHandlerPlugIn>(data[..length]).ConfigureAwait(false);

        this._view.Verify(v => v.ShowResultAsync(MarketAction.Sell, MarketActionResult.Success), Times.Once);
        Assert.That(this._player.Inventory.Items.Sum(item => item.Durability), Is.EqualTo(expectedRest));
    }

    /// <summary>
    /// Messages with numbers which don't exist and too short ones do no harm.
    /// </summary>
    [Test]
    public async Task WrongMessagesDoNoHarmAsync()
    {
        var wrong = Enumerable.Repeat(byte.MaxValue, MarketListRequest.Length).ToArray();
        await this.HandleAsync<MarketListRequestHandlerPlugIn>(wrong).ConfigureAwait(false);
        this._view.Verify(v => v.ShowPageAsync(It.Is<MarketWindowPage>(page => page.Listings.Count == 0)), Times.Once);

        await this.HandleAsync<MarketListRequestHandlerPlugIn>(new byte[5]).ConfigureAwait(false);
        await this.HandleAsync<MarketSellRequestHandlerPlugIn>(new byte[5]).ConfigureAwait(false);
        await this.HandleAsync<MarketBuyRequestHandlerPlugIn>(new byte[5]).ConfigureAwait(false);
        await this.HandleAsync<MarketTakeRequestHandlerPlugIn>(new byte[5]).ConfigureAwait(false);
        this._view.Verify(v => v.ShowPageAsync(It.IsAny<MarketWindowPage>()), Times.Once);
        this._view.Verify(v => v.ShowResultAsync(It.IsAny<MarketAction>(), It.IsAny<MarketActionResult>()), Times.Never);

        await this.HandleAsync<MarketBuyRequestHandlerPlugIn>(new byte[MarketBuyRequest.Length]).ConfigureAwait(false);
        this._view.Verify(v => v.ShowResultAsync(MarketAction.Buy, MarketActionResult.ListingNotAvailable), Times.Once);
    }

    private static byte[] CreateSellRequest(Item item)
    {
        var data = new byte[MarketSellRequest.Length];
        var request = new MarketSellRequest(data) { Soul = 2, SilverMedal = 200 };
        item.GetId().TryWriteBytes(request.ItemId);
        Convert.FromHexString(MarketItemDescription.Create(item).GetVersion()).CopyTo(request.ItemVersion);
        return data;
    }

    private static byte[] CreateListRequest(byte currency, string searchText)
    {
        var data = new byte[MarketListRequest.Length];
        _ = new MarketListRequest(data) { Currency = currency, SearchText = searchText, PageSize = 8, MinimumLevel = 5 };
        return data;
    }

    private ValueTask HandleAsync<THandler>(byte[] data)
        where THandler : ISubPacketHandlerPlugIn, new()
        => new THandler().HandlePacketAsync(this._player, data);
}
