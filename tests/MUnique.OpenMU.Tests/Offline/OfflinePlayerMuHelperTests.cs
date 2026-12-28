// <copyright file="OfflinePlayerMuHelperTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.Offline;

using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MuHelper;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameServer.RemoteView.MuHelper;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Tests for <see cref="OfflinePlayerMuHelper"/>.
/// </summary>
[TestFixture]
public class OfflinePlayerMuHelperTests
{
    private IGameContext _gameContext = null!;

    /// <summary>
    /// Sets up a fresh game context before each test.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._gameContext = GameContextTestHelper.CreateGameContext();
    }

    /// <summary>
    /// Tests that the intelligence can be created and started.
    /// </summary>
    [Test]
    public async ValueTask StartsWithoutExceptionAsync()
    {
        // Arrange
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);

        // Act
        var intelligence = new OfflinePlayerMuHelper(player);
        intelligence.Start();

        intelligence?.Dispose();
    }

    /// <summary>
    /// Tests that disposing the intelligence twice does not throw.
    /// </summary>
    [Test]
    public async ValueTask DisposeTwiceDoesNotThrowAsync()
    {
        // Arrange
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        var intelligence = new OfflinePlayerMuHelper(player);
        intelligence.Start();

        // Act & Assert
        intelligence.Dispose();
        intelligence.Dispose();
    }

    /// <summary>
    /// Tests that the running offline session picks up an item only for an account with VIP status, for a bot,
    /// or when the restriction is switched off. Zen is picked up in every case.
    /// </summary>
    /// <param name="vipDays">The remaining days of the VIP status; 0 means no VIP, and a negative value an expired one.</param>
    /// <param name="isBot">Whether the account belongs to a bot.</param>
    /// <param name="onlyForVip">The value of <see cref="MuHelperConfiguration.OfflineItemPickupOnlyForVip"/>.</param>
    /// <param name="isPickedUp">Whether the item is expected to be picked up.</param>
    [TestCase(0, false, true, false)]
    [TestCase(-1, false, true, false)]
    [TestCase(30, false, true, true)]
    [TestCase(0, true, true, true)]
    [TestCase(0, false, false, true)]
    public async ValueTask PicksUpItemsOnlyForVipAsync(int vipDays, bool isBot, bool onlyForVip, bool isPickedUp)
    {
        // Arrange
        this.SetOnlyForVip(onlyForVip);
        var player = await this.CreateOfflinePlayerAsync().ConfigureAwait(false);
        SetVip(player.Account!, vipDays);
        player.Account!.IsBot = isBot;
        player.StartTimestamp = DateTime.UtcNow;
        GiveMoney(player); // without Zen, the session ends before it picks up anything
        player.Attributes!.AddElement(new SimpleElement(1, AggregateType.AddRaw), Stats.MoneyAmountRate);
        player.MuHelperSettings = new MuHelperSettings { PickAllItems = true, ObtainRange = 3 };
        var map = player.CurrentMap!;
        var drop = new DroppedItem(CreateItem(), player.Position, map, player);
        var money = new DroppedMoney(200, player.Position, map);
        await map.AddAsync(drop).ConfigureAwait(false);
        await map.AddAsync(money).ConfigureAwait(false);

        // Act
        await using var intelligence = new OfflinePlayerMuHelper(player);
        intelligence.Start();
        for (var i = 0; i < 50 && map.GetObject(money.Id) is not null; i++)
        {
            await Task.Delay(100).ConfigureAwait(false);
        }

        await Task.Delay(1000).ConfigureAwait(false); // at least one more tick

        // Assert
        Assert.That(map.GetObject(money.Id), Is.Null, "Zen is picked up for everyone");
        Assert.That(map.GetObject(drop.Id) is null, Is.EqualTo(isPickedUp));
    }

    /// <summary>
    /// Tests that a player without VIP is told once, at the first start of the MU Helper, that an offline session
    /// doesn't pick up items, because <c>/offlevel</c> itself closes the game at once.
    /// </summary>
    /// <param name="vipDays">The remaining days of the VIP status; 0 means no VIP.</param>
    /// <param name="onlyForVip">The value of <see cref="MuHelperConfiguration.OfflineItemPickupOnlyForVip"/>.</param>
    /// <param name="expectedMessages">The expected number of messages.</param>
    [TestCase(0, true, 1)]
    [TestCase(30, true, 0)]
    [TestCase(0, false, 0)]
    public async ValueTask TellsPlayerWithoutVipOnceAsync(int vipDays, bool onlyForVip, int expectedMessages)
    {
        // Arrange
        this.SetOnlyForVip(onlyForVip);
        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
        SetVip(player.Account!, vipDays);
        player.Attributes![Stats.Level] = 10;
        GiveMoney(player);

        // Act
        for (var i = 0; i < 2; i++)
        {
            Assert.That(await player.MuHelper.TryStartAsync().ConfigureAwait(false), Is.True);
            await player.MuHelper.StopAsync().ConfigureAwait(false);
        }

        // Assert
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Verify(p => p.ShowMessageAsync("Without VIP, /offlevel picks up only Zen, no items.", MessageType.BlueNormal), Times.Exactly(expectedMessages));
    }

    private static void SetVip(Account account, int days)
    {
        var grants = new List<AccountAttributeGrant>();
        if (days != 0)
        {
            grants.Add(new Persistence.BasicModel.AccountAttributeGrant { Attribute = Stats.IsVip, Value = 1, ValidUntil = DateTime.UtcNow.AddDays(days) });
        }

        Mock.Get(account).Setup(a => a.AttributeGrants).Returns(grants);
    }

    private static void GiveMoney(Player player)
    {
        player.GameContext.Configuration.MaximumInventoryMoney = 2_000_000;
        player.Money = 1_000_000;
    }

    private static Item CreateItem()
    {
        var definition = new Mock<ItemDefinition>();
        definition.SetupAllProperties();
        definition.Object.Group = 14;
        definition.Object.Number = 13;
        definition.Object.Width = 1;
        definition.Object.Height = 1;

        var item = new Mock<Item>();
        item.SetupAllProperties();
        item.Setup(i => i.Definition).Returns(definition.Object);
        item.Setup(i => i.ItemOptions).Returns(new List<ItemOptionLink>());
        item.Setup(i => i.ItemSetGroups).Returns(new List<ItemOfItemSet>());
        return item.Object;
    }

    private void SetOnlyForVip(bool value)
        => this._gameContext.FeaturePlugIns.GetPlugIn<MuHelperFeaturePlugIn>()!.Configuration = new MuHelperConfiguration { OfflineItemPickupOnlyForVip = value };

    private async ValueTask<OfflinePlayer> CreateOfflinePlayerAsync()
    {
        return await PlayerTestHelper.CreateOfflineLevelingPlayerAsync(this._gameContext).ConfigureAwait(false);
    }
}
