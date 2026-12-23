// <copyright file="LegendTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Legend;
using MUnique.OpenMU.GameLogic.Properties;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.Character;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence.InMemory;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests for the <see cref="LegendPlugIn"/>.
/// </summary>
[TestFixture]
public class LegendTest
{
    private static int accountCounter;

    private DateTimeOffset _now;
    private Mock<IEventPublisher> _publisher = null!;
    private GameServerContext _game = null!;
    private LegendPlugIn _plugIn = null!;

    /// <summary>
    /// Creates a game server whose plugin has a clock which the test sets.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._now = DateTimeOffset.UtcNow;
        var clock = new Mock<TimeProvider>();
        clock.Setup(c => c.GetUtcNow()).Returns(() => this._now);
        this._publisher = new Mock<IEventPublisher>();
        this._game = CreateGameServerContext(this._publisher.Object);
        this._plugIn = new LegendPlugIn { Clock = clock.Object };
    }

    /// <summary>
    /// Disposes the created game context.
    /// </summary>
    [TearDown]
    public async Task TearDownAsync() => await this._game.DisposeAsync().ConfigureAwait(false);

    /// <summary>Without the status, or after its end, there is no aura and no chat.</summary>
    /// <param name="hasExpiredGrant">If set to <c>true</c>, the account had the status before.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async Task NothingWithoutStatusAsync(bool hasExpiredGrant)
    {
        var player = await this.CreatePlayerAsync(hasExpiredGrant ? this._now.UtcDateTime.AddMinutes(-1) : null, hasExpiredGrant).ConfigureAwait(false);

        await this._plugIn.UpdateAuraAsync(player).ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(player, "/legend Hello").ConfigureAwait(false);
        await this._plugIn.PlayerStateChangedAsync(player, PlayerState.CharacterSelection, PlayerState.EnteredWorld).ConfigureAwait(false);

        Assert.That(HasAura(player), Is.False);
        this._publisher.Verify(p => p.WorldChatMessageAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        VerifyMessage(player, nameof(PlayerMessage.LegendRequired), Times.Once());
        VerifyMessage(player, nameof(PlayerMessage.LegendArrived), Times.Never(), player.Name);
    }

    /// <summary>The aura is only visible, lasts as long as the status, and the player can hide it.</summary>
    [Test]
    public async Task AuraAsync()
    {
        var player = await this.CreatePlayerAsync(this._now.UtcDateTime.AddHours(5)).ConfigureAwait(false);

        await this._plugIn.UpdateAuraAsync(player).ConfigureAwait(false);
        Assert.That(player.MagicEffectList.TryGetEffect(LegendPlugIn.AuraNumber, out var aura), Is.True);
        Assert.That(aura!.PowerUpElements, Is.Empty);
        Assert.That(aura.TimeLeft, Is.EqualTo(TimeSpan.FromHours(5)).Within(TimeSpan.FromMinutes(1)));

        await this._plugIn.HandleCommandAsync(player, "/legend AURA").ConfigureAwait(false);
        Assert.That(HasAura(player), Is.False);
        await this._plugIn.UpdateAuraAsync(player).ConfigureAwait(false);
        Assert.That(HasAura(player), Is.False, "It stays hidden on the next map.");

        await this._plugIn.HandleCommandAsync(player, "/legend aura").ConfigureAwait(false);
        Assert.That(HasAura(player), Is.True);

        this._now += TimeSpan.FromHours(6);
        await this._plugIn.UpdateAuraAsync(player).ConfigureAwait(false);
        Assert.That(HasAura(player), Is.False);
    }

    /// <summary>The timer of an effect can't take the time of a long or permanent status.</summary>
    /// <param name="days">The days of the status; <c>null</c>, if it doesn't end.</param>
    [TestCase(3650)]
    [TestCase(null)]
    public async Task AuraOfLongStatusAsync(int? days)
    {
        var player = await this.CreatePlayerAsync(days is { } count ? this._now.UtcDateTime.AddDays(count) : null).ConfigureAwait(false);

        await this._plugIn.UpdateAuraAsync(player).ConfigureAwait(false);

        Assert.That(HasAura(player), Is.True);
    }

    /// <summary>A message goes to all servers with the sender marked, and the next one has to wait.</summary>
    [Test]
    public async Task ChatHasCooldownAsync()
    {
        var player = await this.CreatePlayerAsync(this._now.UtcDateTime.AddDays(1)).ConfigureAwait(false);

        await this._plugIn.HandleCommandAsync(player, "/legend Hello all").ConfigureAwait(false);
        this._now += TimeSpan.FromSeconds(10);
        await this._plugIn.HandleCommandAsync(player, "/legend Too early").ConfigureAwait(false);
        VerifyMessage(player, nameof(PlayerMessage.LegendWait), Times.Once(), 20);
        this._now += TimeSpan.FromSeconds(20);
        await this._plugIn.HandleCommandAsync(player, "/legend Again").ConfigureAwait(false);

        this._publisher.Verify(p => p.WorldChatMessageAsync(LegendChatSender.Create(player.Name), "Hello all"), Times.Once);
        this._publisher.Verify(p => p.WorldChatMessageAsync(It.IsAny<string>(), "Too early"), Times.Never);
        this._publisher.Verify(p => p.WorldChatMessageAsync(LegendChatSender.Create(player.Name), "Again"), Times.Once);
    }

    /// <summary>A chat ban applies to the Legend chat, too.</summary>
    [Test]
    public async Task ChatBanAsync()
    {
        var player = await this.CreatePlayerAsync(this._now.UtcDateTime.AddDays(1)).ConfigureAwait(false);
        player.Account!.ChatBanUntil = this._now.UtcDateTime.AddMinutes(10);

        await this._plugIn.HandleCommandAsync(player, "/legend Hello").ConfigureAwait(false);

        this._publisher.Verify(p => p.WorldChatMessageAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        VerifyMessage(player, nameof(PlayerMessage.ChatBanMinutesRemaining), Times.Once(), 10);
    }

    /// <summary>The receivers see the name of the character as sender, and the tag in the text.</summary>
    [Test]
    public async Task ChatIsShownWithTagAsync()
    {
        var player = await this.CreatePlayerAsync(null, false).ConfigureAwait(false);

        await LegendPlugIn.ShowChatMessageAsync(player, LegendChatSender.Create("Sender"), "Costs {0}").ConfigureAwait(false);

        Mock.Get(player.ViewPlugIns.GetPlugIn<IChatViewPlugIn>()!)
            .Verify(p => p.ChatMessageAsync("$[Legend] Costs {0}", "Sender", ChatMessageType.Gens), Times.Once);
    }

    /// <summary>The names of characters aren't mistaken for the Legend chat.</summary>
    [Test]
    public void ChatSender()
    {
        Assert.That(LegendChatSender.IsLegend("Legend"), Is.False);
        Assert.That(LegendChatSender.IsLegend(string.Empty), Is.False);
        Assert.That(LegendChatSender.GetName("Legend"), Is.EqualTo("Legend"));
        Assert.That(LegendChatSender.IsLegend(LegendChatSender.Create("Legend")), Is.True);
        Assert.That(LegendChatSender.GetName(LegendChatSender.Create("Legend")), Is.EqualTo("Legend"));
    }

    /// <summary>The fireworks need a safe zone, and the next ones have to wait.</summary>
    [Test]
    public async Task FireworksAsync()
    {
        var player = await this.CreatePlayerAsync(this._now.UtcDateTime.AddDays(1)).ConfigureAwait(false);
        var effects = Mock.Get(player.ViewPlugIns.GetPlugIn<IShowItemDropEffectPlugIn>()!);
        player.CurrentMap!.Terrain.SafezoneMap[player.Position.X, player.Position.Y] = false;

        await this._plugIn.HandleCommandAsync(player, "/legend fire").ConfigureAwait(false);
        effects.Verify(p => p.ShowEffectAsync(It.IsAny<ItemDropEffect>(), It.IsAny<MUnique.OpenMU.Pathfinding.Point>()), Times.Never);

        player.CurrentMap.Terrain.SafezoneMap[player.Position.X, player.Position.Y] = true;
        await this._plugIn.HandleCommandAsync(player, "/legend fire").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(player, "/legend fire").ConfigureAwait(false);
        effects.Verify(p => p.ShowEffectAsync(ItemDropEffect.Fireworks, player.Position), Times.Once);
        VerifyMessage(player, nameof(PlayerMessage.LegendWait), Times.Once(), 300);
    }

    /// <summary>The arrival is announced once per hour, and not at a change of the map.</summary>
    [Test]
    public async Task ArrivalAsync()
    {
        var player = await this.CreatePlayerAsync(this._now.UtcDateTime.AddDays(1)).ConfigureAwait(false);
        await this._game.AddPlayerAsync(player).ConfigureAwait(false);

        await this._plugIn.PlayerStateChangedAsync(player, PlayerState.Dead, PlayerState.EnteredWorld).ConfigureAwait(false);
        VerifyMessage(player, nameof(PlayerMessage.LegendArrived), Times.Never(), player.Name);

        await this._plugIn.PlayerStateChangedAsync(player, PlayerState.CharacterSelection, PlayerState.EnteredWorld).ConfigureAwait(false);
        this._now += TimeSpan.FromMinutes(59);
        await this._plugIn.PlayerStateChangedAsync(player, PlayerState.CharacterSelection, PlayerState.EnteredWorld).ConfigureAwait(false);
        VerifyMessage(player, nameof(PlayerMessage.LegendArrived), Times.Once(), player.Name);

        this._now += TimeSpan.FromMinutes(1);
        await this._plugIn.PlayerStateChangedAsync(player, PlayerState.CharacterSelection, PlayerState.EnteredWorld).ConfigureAwait(false);
        VerifyMessage(player, nameof(PlayerMessage.LegendArrived), Times.Exactly(2), player.Name);
    }

    private static bool HasAura(Player player) => player.MagicEffectList.TryGetEffect(LegendPlugIn.AuraNumber, out _);

    private static void VerifyMessage(Player player, string key, Times times, params object?[] arguments)
        => Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Verify(p => p.ShowMessageAsync(player.GetLocalizedMessage(key, arguments), MessageType.BlueNormal), times);

    private static GameServerContext CreateGameServerContext(IEventPublisher publisher)
    {
        var gameConfiguration = PlayerTestHelper.CreateGameConfiguration();
        var mapInitializer = new MapInitializer(gameConfiguration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var context = new GameServerContext(
            new BasicModel.GameServerDefinition
            {
                ServerID = 1,
                GameConfiguration = gameConfiguration,
                ServerConfiguration = new BasicModel.GameServerConfiguration(),
            },
            new Mock<IGuildServer>().Object,
            publisher,
            new Mock<ILoginServer>().Object,
            new Mock<IFriendServer>().Object,
            new InMemoryPersistenceContextProvider(),
            mapInitializer,
            NullLoggerFactory.Instance,
            GameContextTestHelper.CreatePlugInManager(),
            NullDropGenerator.Instance,
            new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = context.PlugInManager;
        mapInitializer.PathFinderPool = context.PathFinderPool;

        // Nothing should run in the background, which could affect other tests.
        context.StopPeriodicTasks();
        return context;
    }

    private async ValueTask<Player> CreatePlayerAsync(DateTime? validUntil, bool hasGrant = true)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(this._game).ConfigureAwait(false);
        var grants = new List<AccountAttributeGrant>();
        if (hasGrant)
        {
            grants.Add(new BasicModel.AccountAttributeGrant { Attribute = LegendPlugIn.Status, Value = 1, ValidUntil = validUntil });
        }

        // The cooldowns are shared by the servers of the process, so each test needs its own account.
        Mock.Get(player.Account!).Setup(a => a.AttributeGrants).Returns(grants);
        player.Account!.LoginName = $"legend{Interlocked.Increment(ref accountCounter)}";
        player.SelectedCharacter!.Name = "Tester";
        return player;
    }
}
