// <copyright file="MarketControllerTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Web.AdminPanel.API;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.AdminPanel.Operations.AccountMail;
using MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests for the <see cref="MarketController"/>, with which players use the global market on the website.
/// </summary>
[TestFixture]
public class MarketControllerTests
{
    private const string Password = "secret1";

    private readonly Dictionary<string, byte> _online = [];
    private InMemoryPersistenceContextProvider _persistence = null!;
    private GameConfiguration _configuration = null!;
    private MarketController _controller = null!;
    private Mock<IGlobalMarket> _market = null!;
    private InMemoryAdminAuditRepository _audit = null!;
    private PlayerTelegramBot _telegramBot = null!;
    private string _role = null!;
    private string _stamp = null!;

    /// <summary>
    /// Sets up two accounts which have a listing each, and signs in the first one.
    /// </summary>
    /// <returns>The task.</returns>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._persistence = new InMemoryPersistenceContextProvider();
        using (var context = this._persistence.CreateNewContext())
        {
            this._configuration = context.CreateNew<GameConfiguration>();
        }

        using (var context = this._persistence.CreateNewPlayerContext(this._configuration))
        {
            foreach (var name in new[] { "player", "other" })
            {
                var account = context.CreateNew<Account>();
                account.LoginName = name;
                account.PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password, 4);
                var listing = context.CreateNew<MarketListing>();
                listing.AccountId = account.GetId();
                listing.SellerName = "Hero of " + name;
                listing.Price = "14-13-0:3;14-11-5:12";
                listing.ItemDescription = """{"name":"Kris","level":9}""";
            }

            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        this._online.Clear();
        this._role = AdminRoles.Registration;
        this._audit = new InMemoryAdminAuditRepository();
        var login = new Mock<ILoginServer>();
        login.Setup(l => l.GetSnapshotAsync()).Returns(() => ValueTask.FromResult(this._online));
        var gameServer = new Mock<IGameServer>();
        gameServer.Setup(s => s.Id).Returns(1);
        this._market = gameServer.As<IGlobalMarket>();
        this._market.Setup(m => m.Settings).Returns(new MarketSettings(10, 255, null, ["14-13-0", "14-11-5"]));
        var servers = new Mock<IServerProvider>();
        servers.Setup(s => s.Servers).Returns([gameServer.Object]);
        var configurations = new Mock<IDataSource<GameConfiguration>>();
        configurations.Setup(c => c.GetOwnerAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(this._configuration);
        this._telegramBot = new PlayerTelegramBot(this._persistence, servers.Object, new PlayerTelegramSettings(), NullLogger<PlayerTelegramBot>.Instance);
        var executor = AdminOperationTestServices.CreateExecutor("api", this._audit, () => new AdminActor("website-id", "website", "api", [this._role]));
        this._controller = new MarketController(new MarketOperations(this._persistence, configurations.Object, servers.Object, login.Object, executor));
        var accounts = new OwnAccountController(new OwnAccountOperations(this._persistence, configurations.Object, servers.Object, login.Object, new AccountMailSettings(), this._telegramBot, executor));
        this._stamp = (string)(await accounts.SignInAsync("player", new OwnAccountPassword { Password = Password }, CancellationToken.None).ConfigureAwait(false))["stamp"]!;
    }

    /// <summary>Disposes the Telegram bot.</summary>
    [TearDown]
    public void TearDown() => this._telegramBot.Dispose();

    /// <summary>Everybody sees the items on sale, but not to which account they belong.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ListShowsNoAccountsAsync()
    {
        var market = await this._controller.ListAsync(CancellationToken.None).ConfigureAwait(false);

        Assert.That((int?)market["settings"]!["maximumListings"], Is.EqualTo(10));
        Assert.That(market["settings"]!["currencies"]!.AsArray().Select(key => (string?)key), Is.EqualTo(new[] { "14-13-0", "14-11-5" }));
        var listings = market["listings"]!.AsArray();
        Assert.That(listings.Select(l => (string?)l!["seller"]), Is.EquivalentTo(new[] { "Hero of player", "Hero of other" }));
        Assert.That((int?)listings[0]!["price"]!["14-11-5"], Is.EqualTo(12));
        Assert.That((string?)listings[0]!["item"]!["name"], Is.EqualTo("Kris"));
        Assert.That(market.ToJsonString(), Does.Not.Contain("ccount").And.Not.Contain("loginName"));
    }

    /// <summary>What wasn't sold in time isn't shown to the buyers anymore, and the seller sees when the time is over.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ExpiredItemsAreHiddenAsync()
    {
        this._market.Setup(m => m.Settings).Returns(new MarketSettings(10, 255, 24, ["14-13-0"]));
        var now = DateTime.UtcNow;
        using (var context = this._persistence.CreateNewPlayerContext(this._configuration))
        {
            foreach (var listing in await context.GetMarketListingsOnSaleAsync(10).ConfigureAwait(false))
            {
                listing.CreatedAt = listing.SellerName == "Hero of player" ? now.AddHours(-24) : now.AddHours(-23);
            }
        }

        var market = await this._controller.ListAsync(CancellationToken.None).ConfigureAwait(false);
        var own = await this._controller.GetOwnAsync("player", new OwnAccountSession { Stamp = this._stamp }, CancellationToken.None).ConfigureAwait(false);

        Assert.That((double?)market["settings"]!["listingHours"], Is.EqualTo(24));
        Assert.That(market["listings"]!.AsArray().Select(l => (string?)l!["seller"]), Is.EqualTo(new[] { "Hero of other" }));
        Assert.That((DateTime?)own["listings"]!.AsArray().Single()!["expiresUtc"], Is.EqualTo(now));
    }

    /// <summary>A closed market has no settings.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ClosedMarketAsync()
    {
        this._market.Setup(m => m.Settings).Returns((MarketSettings?)null);

        var market = await this._controller.ListAsync(CancellationToken.None).ConfigureAwait(false);

        Assert.That(market["settings"], Is.Null);
    }

    /// <summary>Players see their own listings, and the items of their inventory while they're in the game.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OwnListingsAndItemsAsync()
    {
        this._market.Setup(m => m.GetTraderAsync("player")).ReturnsAsync(new MarketTrader("Hunter", true, [new MarketTraderItem(Guid.NewGuid(), 12, "V1", """{"name":"Bow"}""")]));
        var session = new OwnAccountSession { Stamp = this._stamp };

        var offline = await this._controller.GetOwnAsync("player", session, CancellationToken.None).ConfigureAwait(false);
        this._online["player"] = 1;
        var online = await this._controller.GetOwnAsync("player", session, CancellationToken.None).ConfigureAwait(false);

        Assert.That(offline["trader"], Is.Null);
        Assert.That(offline["listings"]!.AsArray().Select(l => (string?)l!["seller"]), Is.EqualTo(new[] { "Hero of player" }));
        Assert.That((string?)online["trader"]!["character"], Is.EqualTo("Hunter"));
        Assert.That((bool?)online["trader"]!["busy"], Is.True);
        Assert.That((string?)online["trader"]!["items"]![0]!["version"], Is.EqualTo("V1"));
        Assert.That((string?)online["trader"]!["items"]![0]!["item"]!["name"], Is.EqualTo("Bow"));
    }

    /// <summary>The game server of the player does what the player wants, and its result comes back.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ActionsGoToGameServerAsync()
    {
        this._online["player"] = 1;
        var id = Guid.NewGuid();
        var price = new Dictionary<string, int> { ["14-13-0"] = 3 };
        this._market.Setup(m => m.SellAsync("player", id, "V1", price, 2)).ReturnsAsync(MarketActionResult.TooManyListings);
        this._market.Setup(m => m.BuyAsync("player", id)).ReturnsAsync(MarketActionResult.LackOfCurrency);
        this._market.Setup(m => m.TakeAsync("player", id)).ReturnsAsync(MarketActionResult.Success);
        var listing = new MarketListingRequest { Stamp = this._stamp, ListingId = id };

        var sold = await this._controller.SellAsync("player", new MarketSellRequest { Stamp = this._stamp, ItemId = id, ItemVersion = "V1", Price = price, Pieces = 2 }, CancellationToken.None).ConfigureAwait(false);
        var bought = await this._controller.BuyAsync("player", listing, CancellationToken.None).ConfigureAwait(false);
        var taken = await this._controller.TakeAsync("player", listing, CancellationToken.None).ConfigureAwait(false);

        Assert.That(new[] { sold, bought, taken }.Select(result => (string?)result["status"]), Is.EqualTo(new[] { "tooManyListings", "lackOfCurrency", "success" }));
    }

    /// <summary>Who isn't in the game can't trade.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OfflinePlayerCantBuyAsync()
    {
        var result = await this._controller.BuyAsync("player", new MarketListingRequest { Stamp = this._stamp, ListingId = Guid.NewGuid() }, CancellationToken.None).ConfigureAwait(false);

        Assert.That((string?)result["status"], Is.EqualTo("notInGame"));
        this._market.Verify(m => m.BuyAsync(It.IsAny<string>(), It.IsAny<Guid>()), Times.Never);
    }

    /// <summary>The stamp of one account does nothing for another one, and a wrong one does nothing at all.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="isRightStamp">A value indicating whether the stamp of the first account is used.</param>
    [TestCase("other", true)]
    [TestCase("player", false)]
    public void WrongStampIsRefused(string loginName, bool isRightStamp)
    {
        this._online[loginName] = 1;
        var stamp = isRightStamp ? this._stamp : "wrong";

        Assert.ThrowsAsync<AdminOperationException>(async () => await this._controller.GetOwnAsync(loginName, new OwnAccountSession { Stamp = stamp }, CancellationToken.None).ConfigureAwait(false));
        Assert.ThrowsAsync<AdminOperationException>(async () => await this._controller.BuyAsync(loginName, new MarketListingRequest { Stamp = stamp }, CancellationToken.None).ConfigureAwait(false));
        this._market.Verify(m => m.BuyAsync(It.IsAny<string>(), It.IsAny<Guid>()), Times.Never);
    }

    /// <summary>An API key without the registration role is refused.</summary>
    [Test]
    public void OtherRoleIsRefused()
    {
        this._role = AdminRoles.CashShop;

        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this._controller.ListAsync(CancellationToken.None).ConfigureAwait(false));

        Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.Forbidden));
    }
}
