// <copyright file="EventEntriesPerIpAndDayTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.IO;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.PlayerActions.MiniGames;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;
using MUnique.OpenMU.GameLogic.TeamVsTeam;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests for the number of entries per IP address and day of the <see cref="EventAccountsPerIpPlugIn"/>.
/// </summary>
[TestFixture]
public class EventEntriesPerIpAndDayTests
{
    private const string IpAddress = "10.0.0.1";

    private static readonly DateTime Noon = new(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);

    private readonly List<MiniGameContext> _gamesToDispose = [];

    private string _directory = string.Empty;

    private string EntriesPath => Path.Combine(this._directory, "event-entries.json");

    /// <summary>
    /// Creates the path of the directory of the saved entries.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._directory = Path.Combine(Path.GetTempPath(), "event-entries-" + Guid.NewGuid().ToString("N"));
    }

    /// <summary>
    /// Disposes the created games and removes the saved entries.
    /// </summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        foreach (var game in this._gamesToDispose)
        {
            await game.DisposeAsync().ConfigureAwait(false);
        }

        this._gamesToDispose.Clear();
        if (Directory.Exists(this._directory))
        {
            Directory.Delete(this._directory, true);
        }
    }

    /// <summary>
    /// Tests that one account can enter four runs of an event on the same day, but not a fifth.
    /// </summary>
    /// <param name="type">The type of the event.</param>
    [TestCase(MiniGameType.DevilSquare)]
    [TestCase(MiniGameType.BloodCastle)]
    [TestCase(MiniGameType.ChaosCastle)]
    public async Task OneAccountEntersFourTimesAsync(MiniGameType type)
    {
        var plugIn = this.CreatePlugIn();
        var gameContext = GameContextTestHelper.CreateGameContext();
        var player = await CreatePlayerAsync(gameContext, "first", IpAddress).ConfigureAwait(false);

        for (var i = 0; i < 4; i++)
        {
            Assert.That(plugIn.HasEntryLeft(player, type, Noon), Is.True, $"before entry {i + 1}");
            Assert.That(await this.EnterNewRunAsync(plugIn, player, type).ConfigureAwait(false), Is.True, $"entry {i + 1}");
        }

        await this.EndGamesAsync().ConfigureAwait(false);
        Assert.That(plugIn.HasEntryLeft(player, type, Noon), Is.False);
        Assert.That(await this.EnterNewRunAsync(plugIn, player, type).ConfigureAwait(false), Is.False);
    }

    /// <summary>
    /// Tests that the accounts of one IP address share the four entries, that they can enter the same run,
    /// and that another IP address has its own entries.
    /// </summary>
    [Test]
    public async Task AccountsOfIpShareTheEntriesAsync()
    {
        var plugIn = this.CreatePlugIn();
        var gameContext = GameContextTestHelper.CreateGameContext();
        var game = this.CreateGame(gameContext, MiniGameType.DevilSquare);
        for (var i = 0; i < 4; i++)
        {
            Assert.That(await plugIn.TryAdmitForDayAsync(await CreatePlayerAsync(gameContext, "account" + i, IpAddress).ConfigureAwait(false), game, Noon).ConfigureAwait(false), Is.True);
        }

        Assert.That(await plugIn.TryAdmitForDayAsync(await CreatePlayerAsync(gameContext, "account4", IpAddress).ConfigureAwait(false), game, Noon).ConfigureAwait(false), Is.False);
        Assert.That(await plugIn.TryAdmitForDayAsync(await CreatePlayerAsync(gameContext, "account5", "10.0.0.2").ConfigureAwait(false), game, Noon).ConfigureAwait(false), Is.True);
    }

    /// <summary>
    /// Tests that an account doesn't get new entries by changing its IP address.
    /// </summary>
    [Test]
    public async Task OtherIpGivesNoNewEntriesToAccountAsync()
    {
        var plugIn = this.CreatePlugIn();
        var gameContext = GameContextTestHelper.CreateGameContext();
        for (var i = 0; i < 4; i++)
        {
            Assert.That(await this.EnterNewRunAsync(plugIn, await CreatePlayerAsync(gameContext, "first", "10.0.0." + i).ConfigureAwait(false), MiniGameType.DevilSquare).ConfigureAwait(false), Is.True);
        }

        Assert.That(await this.EnterNewRunAsync(plugIn, await CreatePlayerAsync(gameContext, "FIRST", "10.0.0.9").ConfigureAwait(false), MiniGameType.DevilSquare).ConfigureAwait(false), Is.False);
    }

    /// <summary>
    /// Tests that the events are counted separately, and that the next day (at midnight of the time zone of the server) has new entries.
    /// </summary>
    [Test]
    public async Task EventsAndDaysAreSeparateAsync()
    {
        var plugIn = this.CreatePlugIn();
        var gameContext = GameContextTestHelper.CreateGameContext();
        var player = await CreatePlayerAsync(gameContext, "first", IpAddress).ConfigureAwait(false);
        for (var i = 0; i < 4; i++)
        {
            await this.EnterNewRunAsync(plugIn, player, MiniGameType.DevilSquare).ConfigureAwait(false);
        }

        await this.EndGamesAsync().ConfigureAwait(false);
        Assert.That(plugIn.HasEntryLeft(player, MiniGameType.DevilSquare, Noon), Is.False);
        Assert.That(plugIn.HasEntryLeft(player, MiniGameType.BloodCastle, Noon), Is.True);
        Assert.That(plugIn.HasEntryLeft(player, MiniGameType.ChaosCastle, Noon), Is.True);

        var midnight = TimeZoneInfo.ConvertTimeToUtc(TimeZoneInfo.ConvertTimeFromUtc(Noon, gameContext.ServerTimeZone).Date.AddDays(1), gameContext.ServerTimeZone);
        Assert.That(plugIn.HasEntryLeft(player, MiniGameType.DevilSquare, midnight.AddSeconds(-1)), Is.False);
        Assert.That(plugIn.HasEntryLeft(player, MiniGameType.DevilSquare, midnight), Is.True);
    }

    /// <summary>
    /// Tests that an account which returns to the same run doesn't need another entry, also when none is left.
    /// </summary>
    [Test]
    public async Task ReturnToSameRunIsFreeAsync()
    {
        var plugIn = this.CreatePlugIn(maximum: 1);
        var gameContext = GameContextTestHelper.CreateGameContext();
        var player = await CreatePlayerAsync(gameContext, "first", IpAddress).ConfigureAwait(false);
        var game = this.CreateGame(gameContext, MiniGameType.ChaosCastle);

        Assert.That(await plugIn.TryAdmitForDayAsync(player, game, Noon).ConfigureAwait(false), Is.True);
        Assert.That(plugIn.HasEntryLeft(player, MiniGameType.ChaosCastle, Noon), Is.True);
        Assert.That(await plugIn.TryAdmitForDayAsync(player, game, Noon).ConfigureAwait(false), Is.True);

        await this.EndGamesAsync().ConfigureAwait(false);
        Assert.That(plugIn.HasEntryLeft(player, MiniGameType.ChaosCastle, Noon), Is.False);
    }

    /// <summary>
    /// Tests that the group for which the room is opened uses up its entries, too: it's a member of the room from the beginning.
    /// </summary>
    [Test]
    public async Task GroupWhichOpensTheRoomUsesUpItsEntriesAsync()
    {
        var plugInConfiguration = new PlugInConfiguration { TypeId = typeof(EventAccountsPerIpPlugIn).GUID, IsActive = true };
        var gameContext = GameContextTestHelper.CreateGameContext([plugInConfiguration]);
        var plugIn = EventAccountsPerIpPlugIn.GetActive(gameContext)!;
        plugIn.Configuration = this.CreateConfiguration(1);
        var player = await CreatePlayerAsync(gameContext, "first", IpAddress).ConfigureAwait(false);
        var slot = new InstancedMiniGameSlot(MiniGameType.DevilSquare, DevilSquareStartConfiguration.Default, DateTime.UtcNow);
        var game = this.CreateGame(gameContext, MiniGameType.DevilSquare);
        game.SetInstanceSettings(new InstancedMiniGameSettings(slot, [player.SelectedCharacter!.Id], new PartySizeScaling(), true));
        Assert.That(game.InstanceSettings!.IsMember(player), Is.True);

        Assert.That(await game.TryEnterAsync(player).ConfigureAwait(false), Is.EqualTo(EnterResult.Success));

        await this.EndGamesAsync().ConfigureAwait(false);
        Assert.That(plugIn.HasEntryLeft(player, MiniGameType.DevilSquare, DateTime.UtcNow), Is.False);
    }

    /// <summary>
    /// Tests that a player whose IP address changed, e.g. on a phone, returns to its run without another entry.
    /// </summary>
    [Test]
    public async Task ReturnWithOtherIpIsFreeAsync()
    {
        var plugIn = this.CreatePlugIn(maximum: 1);
        var gameContext = GameContextTestHelper.CreateGameContext();
        var game = this.CreateGame(gameContext, MiniGameType.BloodCastle);

        Assert.That(await plugIn.TryAdmitForDayAsync(await CreatePlayerAsync(gameContext, "first", IpAddress).ConfigureAwait(false), game, Noon).ConfigureAwait(false), Is.True);
        var returning = await CreatePlayerAsync(gameContext, "first", "10.0.0.2").ConfigureAwait(false);
        Assert.That(plugIn.HasEntryLeft(returning, MiniGameType.BloodCastle, Noon), Is.True);
        Assert.That(await plugIn.TryAdmitForDayAsync(returning, game, Noon).ConfigureAwait(false), Is.True);
    }

    /// <summary>
    /// Tests that the entries are still used up after a restart of the server.
    /// </summary>
    [Test]
    public async Task EntriesSurviveRestartAsync()
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        var player = await CreatePlayerAsync(gameContext, "first", IpAddress).ConfigureAwait(false);
        var beforeRestart = this.CreatePlugIn();
        for (var i = 0; i < 4; i++)
        {
            await this.EnterNewRunAsync(beforeRestart, player, MiniGameType.BloodCastle).ConfigureAwait(false);
        }

        var afterRestart = this.CreatePlugIn();
        Assert.That(afterRestart.HasEntryLeft(player, MiniGameType.BloodCastle, Noon), Is.False);
        Assert.That(afterRestart.HasEntryLeft(player, MiniGameType.DevilSquare, Noon), Is.True);

        // The entries of the day before are dropped from the file with the next entry.
        Assert.That(await afterRestart.TryAdmitForDayAsync(player, this.CreateGame(gameContext, MiniGameType.DevilSquare), Noon.AddDays(1)).ConfigureAwait(false), Is.True);
        var saved = await File.ReadAllTextAsync(this.EntriesPath).ConfigureAwait(false);
        Assert.That(saved, Does.Contain("\"DevilSquare\"").And.Not.Contain("\"BloodCastle\""));
    }

    /// <summary>
    /// Tests that a damaged file doesn't keep the players out of the events.
    /// </summary>
    [Test]
    public async Task DamagedFileStartsCountingAgainAsync()
    {
        Directory.CreateDirectory(this._directory);
        await File.WriteAllTextAsync(this.EntriesPath, "{ damaged").ConfigureAwait(false);
        var player = await CreatePlayerAsync(GameContextTestHelper.CreateGameContext(), "first", IpAddress).ConfigureAwait(false);

        Assert.That(await this.EnterNewRunAsync(this.CreatePlugIn(), player, MiniGameType.DevilSquare).ConfigureAwait(false), Is.True);
        Assert.That(await File.ReadAllTextAsync(this.EntriesPath).ConfigureAwait(false), Does.Contain("first"));
    }

    /// <summary>
    /// Tests that the members of a party with the same IP address need an entry each.
    /// </summary>
    [Test]
    public async Task PartyMembersOfSameIpNeedAnEntryEachAsync()
    {
        var plugIn = this.CreatePlugIn(maximum: 2);
        var gameContext = GameContextTestHelper.CreateGameContext();
        var first = await CreatePlayerAsync(gameContext, "first", IpAddress).ConfigureAwait(false);
        var second = await CreatePlayerAsync(gameContext, "second", IpAddress).ConfigureAwait(false);
        var third = await CreatePlayerAsync(gameContext, "third", IpAddress).ConfigureAwait(false);
        var other = await CreatePlayerAsync(gameContext, "other", "10.0.0.2").ConfigureAwait(false);

        Assert.That(plugIn.HasEntryLeft(second, MiniGameType.DevilSquare, Noon, [first, other]), Is.True);
        Assert.That(plugIn.HasEntryLeft(third, MiniGameType.DevilSquare, Noon, [first, other, second]), Is.False);
        Assert.That(plugIn.HasEntryLeft(other, MiniGameType.DevilSquare, Noon, [first, second, third]), Is.True);
    }

    /// <summary>
    /// Tests the active plugin with real runs: another account of the same IP address can enter the same run,
    /// a refused entry is a failure, and a cancelled entry doesn't count.
    /// </summary>
    [Test]
    public async Task CancelledEntryIsGivenBackAsync()
    {
        var plugInConfiguration = new PlugInConfiguration { TypeId = typeof(EventAccountsPerIpPlugIn).GUID, IsActive = true };
        var gameContext = GameContextTestHelper.CreateGameContext([plugInConfiguration]);
        EventAccountsPerIpPlugIn.GetActive(gameContext)!.Configuration = this.CreateConfiguration(2);
        Assert.That(EventAccountsPerIpPlugIn.GetDailyLimit(gameContext, MiniGameType.DevilSquare), Is.Not.Null);
        Assert.That(EventAccountsPerIpPlugIn.GetDailyLimit(gameContext, MiniGameType.IllusionTemple), Is.Null);
        var game = this.CreateGame(gameContext, MiniGameType.DevilSquare);
        var first = await CreatePlayerAsync(gameContext, "first", IpAddress).ConfigureAwait(false);
        var second = await CreatePlayerAsync(gameContext, "second", IpAddress).ConfigureAwait(false);
        var third = await CreatePlayerAsync(gameContext, "third", IpAddress).ConfigureAwait(false);

        Assert.That(await game.TryEnterAsync(first).ConfigureAwait(false), Is.EqualTo(EnterResult.Success));
        Assert.That(await game.TryEnterAsync(second).ConfigureAwait(false), Is.EqualTo(EnterResult.Success));
        Assert.That(await game.TryEnterAsync(third).ConfigureAwait(false), Is.EqualTo(EnterResult.Failed));

        await game.CancelEntryAsync(second).ConfigureAwait(false);
        Assert.That(await game.TryEnterAsync(third).ConfigureAwait(false), Is.EqualTo(EnterResult.Success));
        Assert.That(await game.TryEnterAsync(second).ConfigureAwait(false), Is.EqualTo(EnterResult.Failed));
    }

    /// <summary>
    /// Tests that entries at the same moment don't exceed the limit.
    /// </summary>
    [Test]
    public async Task SimultaneousEntriesDoNotExceedTheLimitAsync()
    {
        var plugIn = this.CreatePlugIn();
        var gameContext = GameContextTestHelper.CreateGameContext();
        var game = this.CreateGame(gameContext, MiniGameType.DevilSquare);
        var players = new List<Player>();
        for (var i = 0; i < 20; i++)
        {
            players.Add(await CreatePlayerAsync(gameContext, "account" + i, IpAddress).ConfigureAwait(false));
        }

        var results = await Task.WhenAll(players.Select(p => Task.Run(async () => await plugIn.TryAdmitForDayAsync(p, game, Noon).ConfigureAwait(false)))).ConfigureAwait(false);

        Assert.That(results.Count(admitted => admitted), Is.EqualTo(4));
    }

    /// <summary>
    /// Tests that the Team vs Team still admits only one account of an IP address, although the other events are limited per day.
    /// </summary>
    /// <param name="maximumEntries">The configured entries per IP address and day.</param>
    [TestCase(4)]
    [TestCase(EventAccountsPerIpConfiguration.UnlimitedEntries)]
    public async Task TeamVsTeamKeepsOneAccountPerIpAsync(int maximumEntries)
    {
        var gameContext = GameContextTestHelper.CreateGameContext([new PlugInConfiguration { TypeId = typeof(EventAccountsPerIpPlugIn).GUID, IsActive = true }]);
        EventAccountsPerIpPlugIn.GetActive(gameContext)!.Configuration = this.CreateConfiguration(maximumEntries);
        var teamVsTeam = new TeamVsTeamPlugIn { Configuration = TeamVsTeamConfiguration.Default };
        var state = teamVsTeam.GetState(gameContext);
        state.State = PeriodicTaskState.Prepared;
        var first = await CreatePlayerAsync(gameContext, "first", IpAddress).ConfigureAwait(false);
        var second = await CreatePlayerAsync(gameContext, "second", IpAddress).ConfigureAwait(false);

        await teamVsTeam.TryRegisterAsync(first).ConfigureAwait(false);
        await teamVsTeam.TryRegisterAsync(second).ConfigureAwait(false);

        Assert.That(state.Registered, Is.EquivalentTo(new[] { first }));
    }

    /// <summary>
    /// Without a limit, an account enters again and again, and all accounts of an IP address enter the same run,
    /// while the Team vs Team still takes only one of them.
    /// </summary>
    /// <param name="type">The type of the mini game.</param>
    [TestCase(MiniGameType.DevilSquare)]
    [TestCase(MiniGameType.BloodCastle)]
    [TestCase(MiniGameType.ChaosCastle)]
    public async Task UnlimitedEntriesAdmitEveryoneAsync(MiniGameType type)
    {
        var gameContext = GameContextTestHelper.CreateGameContext([new PlugInConfiguration { TypeId = typeof(EventAccountsPerIpPlugIn).GUID, IsActive = true }]);
        var plugIn = EventAccountsPerIpPlugIn.GetActive(gameContext)!;
        plugIn.Configuration = this.CreateConfiguration(EventAccountsPerIpConfiguration.UnlimitedEntries);
        Assert.That(EventAccountsPerIpPlugIn.AreEntriesUnlimited(gameContext, type), Is.True);
        Assert.That(EventAccountsPerIpPlugIn.GetDailyLimit(gameContext, type), Is.Null);

        var first = await CreatePlayerAsync(gameContext, "first", IpAddress).ConfigureAwait(false);
        for (var run = 0; run < 9; run++)
        {
            var game = this.CreateGame(gameContext, type);
            Assert.That(await game.TryEnterAsync(first).ConfigureAwait(false), Is.EqualTo(EnterResult.Success), $"run {run}");
            for (var i = 0; i < 9; i++)
            {
                var other = await CreatePlayerAsync(gameContext, "other" + i, IpAddress).ConfigureAwait(false);
                Assert.That(await game.TryEnterAsync(other).ConfigureAwait(false), Is.EqualTo(EnterResult.Success), $"run {run}, account {i}");
            }

            await game.CancelEntryAsync(first).ConfigureAwait(false);
        }

        Assert.That(File.Exists(this.EntriesPath), Is.False, "nothing is counted");
    }

    /// <summary>
    /// Zero keeps its former meaning: one entry per account and day, which isn't unlimited.
    /// </summary>
    [Test]
    public void ZeroIsNotUnlimited()
    {
        var gameContext = GameContextTestHelper.CreateGameContext([new PlugInConfiguration { TypeId = typeof(EventAccountsPerIpPlugIn).GUID, IsActive = true }]);
        var plugIn = EventAccountsPerIpPlugIn.GetActive(gameContext)!;
        foreach (var maximum in new[] { 0, 4 })
        {
            plugIn.Configuration = this.CreateConfiguration(maximum);
            Assert.That(EventAccountsPerIpPlugIn.AreEntriesUnlimited(gameContext, MiniGameType.DevilSquare), Is.False);
        }

        plugIn.Configuration = this.CreateConfiguration(-1);
        Assert.That(EventAccountsPerIpPlugIn.AreEntriesUnlimited(gameContext, MiniGameType.IllusionTemple), Is.False, "an event without a daily limit");
    }

    private static async ValueTask<Player> CreatePlayerAsync(IGameContext gameContext, string loginName, string ipAddress)
    {
        var player = new IpTestPlayer(gameContext, ipAddress);
        await PlayerTestHelper.EnterWorldAsync(player, PlayerTestHelper.CreateCharacter(gameContext)).ConfigureAwait(false);
        player.Account = new Account { LoginName = loginName };
        return player;
    }

    private EventAccountsPerIpConfiguration CreateConfiguration(int maximum)
        => new() { MaximumEntriesPerIpAndDay = maximum, EntriesDirectoryPath = this._directory };

    private EventAccountsPerIpPlugIn CreatePlugIn(int maximum = 4)
        => new() { Configuration = this.CreateConfiguration(maximum) };

    private async ValueTask<bool> EnterNewRunAsync(EventAccountsPerIpPlugIn plugIn, Player player, MiniGameType type)
    {
        await this.EndGamesAsync().ConfigureAwait(false);
        return await plugIn.TryAdmitForDayAsync(player, this.CreateGame(player.GameContext, type), Noon).ConfigureAwait(false);
    }

    private async ValueTask EndGamesAsync()
    {
        foreach (var game in this._gamesToDispose)
        {
            await game.DisposeAsync().ConfigureAwait(false);
        }
    }

    private MiniGameContext CreateGame(IGameContext gameContext, MiniGameType type)
    {
        var definitionMock = new Mock<MiniGameDefinition>();
        definitionMock.SetupGet(d => d.Rewards).Returns(new List<MiniGameReward>());
        definitionMock.SetupGet(d => d.SpawnWaves).Returns(new List<MiniGameSpawnWave>());
        definitionMock.SetupGet(d => d.ChangeEvents).Returns(new List<MiniGameChangeEvent>());
        definitionMock.SetupGet(d => d.Entrance).Returns(new ExitGate { Map = gameContext.Configuration.Maps.First(m => m.Number == 0) });
        var definition = definitionMock.Object;
        definition.Type = type;
        definition.MapCreationPolicy = MiniGameMapCreationPolicy.Shared;
        definition.MaximumPlayerCount = 10;
        var mapInitializer = new Mock<IMapInitializer>();
        mapInitializer.Setup(m => m.CreateGameMap(It.IsAny<GameMapDefinition>()))
            .Returns<GameMapDefinition>(map => new GameMap(map, TimeSpan.FromMinutes(1), 16));
        var game = new MiniGameContext(new MiniGameMapKey(0, 0, string.Empty), definition, gameContext, mapInitializer.Object);
        this._gamesToDispose.Add(game);
        return game;
    }

    private sealed class IpTestPlayer : Player, IHasIpAddress
    {
        public IpTestPlayer(IGameContext gameContext, string ipAddress)
            : base(gameContext)
        {
            this.IpAddress = ipAddress;
        }

        public string? IpAddress { get; }

        protected override ICustomPlugInContainer<IViewPlugIn> CreateViewPlugInContainer()
        {
            return new MockViewPlugInContainer();
        }
    }
}
