// <copyright file="CharacterNotificationsPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.IO;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.MuHelper;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlugIns.CharacterNotifications;
using MUnique.OpenMU.GameLogic.Resets;
using MUnique.OpenMU.GameLogic.Views.MuHelper;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests for the <see cref="CharacterNotificationsPlugIn"/>.
/// </summary>
[TestFixture]
public class CharacterNotificationsPlugInTest
{
    private const int HunterMoney = 1_000_000;

    private readonly List<GameEvent> _events = [];
    private readonly ManualTimeProvider _time = new();
    private string _directory = null!;
    private GameServerContext _game = null!;
    private CharacterNotificationsPlugIn _plugIn = null!;

    private string FilePath => Path.Combine(this._directory, $"characters-in-game-{this._game.Id}.json");

    /// <summary>
    /// Creates a game server and the plugin with an own directory.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._events.Clear();
        this._directory = Path.Combine(Path.GetTempPath(), "openmu-character-notifications-" + Guid.NewGuid().ToString("N"));
        this._game = this.CreateGameServer();
        this._plugIn = this.CreatePlugIn();
    }

    /// <summary>
    /// Deletes the files and stops the timers.
    /// </summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        await this._game.DisposeAsync().ConfigureAwait(false);
        if (Directory.Exists(this._directory))
        {
            Directory.Delete(this._directory, true);
        }
    }

    /// <summary>
    /// Tests that a death is reported with the killer and the map, but not every death within a short time.
    /// </summary>
    [Test]
    public async Task DeathIsReportedOnceInAWhileAsync()
    {
        var player = await CreatePlayerAsync(this._game, "Hero").ConfigureAwait(false);
        var killer = await CreatePlayerAsync(this._game, "Killer").ConfigureAwait(false);

        await this._plugIn.AttackableGotKilledAsync(player, killer).ConfigureAwait(false);
        this._time.Advance(TimeSpan.FromMinutes(4));
        await this._plugIn.AttackableGotKilledAsync(player, killer).ConfigureAwait(false);

        Assert.That(this._events, Has.Count.EqualTo(1));
        var died = (CharacterDiedEvent)this._events[0];
        Assert.That((died.CharacterName, died.KillerName, died.IsOffline), Is.EqualTo(("Hero", "Killer", false)));
        Assert.That(died.MapName, Is.EqualTo(player.CurrentMap!.Definition.Name.ValueInNeutralLanguage));

        this._time.Advance(TimeSpan.FromMinutes(1));
        await this._plugIn.AttackableGotKilledAsync(player, null).ConfigureAwait(false);
        await this._plugIn.AttackableGotKilledAsync(killer, player).ConfigureAwait(false);

        Assert.That(this._events.Cast<CharacterDiedEvent>().Select(e => (e.CharacterName, e.KillerName)).Skip(1), Is.EqualTo(new[] { ("Hero", null), ("Killer", "Hero") }));
    }

    /// <summary>
    /// Tests that a death in an event isn't reported.
    /// </summary>
    [Test]
    public async Task DeathInEventIsNotReportedAsync()
    {
        var player = await CreatePlayerAsync(this._game, "Hero").ConfigureAwait(false);
        player.CurrentMiniGame = (MiniGameContext)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(MiniGameContext));

        await this._plugIn.AttackableGotKilledAsync(player, null).ConfigureAwait(false);

        player.CurrentMiniGame = null;
        Assert.That(this._events, Is.Empty);
    }

    /// <summary>
    /// Tests that the deaths in a duel aren't reported, also not the last one, which may have finished it already.
    /// </summary>
    /// <param name="state">The state of the duel.</param>
    /// <param name="isReported">If set to <c>true</c>, the death is reported.</param>
    [TestCase(DuelState.DuelStarted, false)]
    [TestCase(DuelState.DuelFinished, false)]
    [TestCase(DuelState.DuelRequested, true)]
    public async Task DeathInDuelIsNotReportedAsync(DuelState state, bool isReported)
    {
        var player = await CreatePlayerAsync(this._game, "Hero").ConfigureAwait(false);
        var opponent = await CreatePlayerAsync(this._game, "Opponent").ConfigureAwait(false);
        player.DuelRoom = new DuelRoom(new Persistence.BasicModel.DuelArea(), player, opponent) { State = state };

        await this._plugIn.AttackableGotKilledAsync(player, opponent).ConfigureAwait(false);

        player.DuelRoom = null;
        Assert.That(this._events, Has.Count.EqualTo(isReported ? 1 : 0));
    }

    /// <summary>
    /// Tests the messages about a character which was in the game at a restart.
    /// </summary>
    /// <param name="wasHunting">If set to <c>true</c>, it was hunting automatically before the restart.</param>
    /// <param name="isHunting">If set to <c>true</c>, it hunts automatically after it came back.</param>
    /// <param name="seconds">The seconds in the game, after which it's reported.</param>
    /// <param name="expected">The expected outcome.</param>
    [TestCase(true, true, 5, RestartOutcome.HuntingGoesOn)]
    [TestCase(true, false, 60, RestartOutcome.ReturnedWithoutHunting)]
    [TestCase(false, false, 5, RestartOutcome.Returned)]
    [TestCase(false, true, 5, RestartOutcome.Returned)]
    public async Task ReturnAfterRestartIsReportedAsync(bool wasHunting, bool isHunting, int seconds, RestartOutcome expected)
    {
        await CreatePlayerAsync(this._game, "Hero", wasHunting).ConfigureAwait(false);
        await using var restarted = await this.RestartAsync().ConfigureAwait(false);
        await this.RunAsync(restarted, 40).ConfigureAwait(false);
        Assert.That(this._events, Is.Empty);

        var player = await CreatePlayerAsync(restarted, "Hero", isHunting).ConfigureAwait(false);
        SetSafezone(player);
        await this.RunAsync(restarted, seconds).ConfigureAwait(false);
        Assert.That(this._events, Is.Empty, "it's not sure yet");
        await this.RunAsync(restarted, 1).ConfigureAwait(false);

        Assert.That(this._events.Cast<CharacterAfterRestartEvent>().Select(e => (e.CharacterName, e.Outcome)), Is.EqualTo(new[] { ("Hero", expected) }));
        await this.RunAsync(restarted, 400).ConfigureAwait(false);
        Assert.That(this._events, Has.Count.EqualTo(1), "it's reported once");
    }

    /// <summary>
    /// Tests that a character which doesn't come back within the time is reported, also when the server is restarted once more in the meantime.
    /// </summary>
    [Test]
    public async Task MissingCharacterIsReportedAsync()
    {
        await CreatePlayerAsync(this._game, "Hero", true).ConfigureAwait(false);
        await using var restarted = await this.RestartAsync().ConfigureAwait(false);
        await this.RunAsync(restarted, 100).ConfigureAwait(false);
        await using var restartedAgain = await this.RestartAsync(restarted).ConfigureAwait(false);

        await this.RunAsync(restartedAgain, 300).ConfigureAwait(false);
        Assert.That(this._events, Is.Empty);
        await this.RunAsync(restartedAgain, 1).ConfigureAwait(false);

        Assert.That(this._events.Cast<CharacterAfterRestartEvent>().Select(e => (e.CharacterName, e.Outcome)), Is.EqualTo(new[] { ("Hero", RestartOutcome.NotReturned) }));
        await using var restartedLater = await this.RestartAsync(restartedAgain).ConfigureAwait(false);
        await this.RunAsync(restartedLater, 400).ConfigureAwait(false);
        Assert.That(this._events, Has.Count.EqualTo(1), "it's not expected anymore after that");
    }

    /// <summary>
    /// Tests that nothing is reported about a character which left the game before the restart, or whose player plays another one now.
    /// </summary>
    [Test]
    public async Task PlayersWhoKnowAreNotBotheredAsync()
    {
        await CreatePlayerAsync(this._game, "Hero", true).ConfigureAwait(false);
        var leaving = await CreatePlayerAsync(this._game, "Leaver", true).ConfigureAwait(false);
        await this.RunAsync(this._game, 6).ConfigureAwait(false);
        await leaving.DisconnectAsync().ConfigureAwait(false);
        await this._game.RemovePlayerAsync(leaving).ConfigureAwait(false);
        await using var restarted = await this.RestartAsync().ConfigureAwait(false);

        var other = await CreatePlayerAsync(restarted, "Other").ConfigureAwait(false);
        other.Account!.LoginName = "Hero-login";
        await this.RunAsync(restarted, 400).ConfigureAwait(false);

        Assert.That(this._events, Is.Empty);
    }

    /// <summary>
    /// Tests that the MU Helper goes on after a restart: around the same place, with the same start time, and without paying the start again.
    /// </summary>
    [Test]
    public async Task HelperGoesOnAfterRestartAsync()
    {
        var before = await CreateHunterAsync(this._game).ConfigureAwait(false);
        before.Position = new Point(100, 50);
        Assert.That(await before.MuHelper.TryStartAsync().ConfigureAwait(false), Is.True);
        var startedAt = before.MuHelper.StartedAtUtc!.Value;
        before.Position = new Point(106, 53);
        await using var restarted = await this.RestartAsync().ConfigureAwait(false);
        await this.RunAsync(restarted, 30).ConfigureAwait(false);

        var player = await CreateHunterAsync(restarted).ConfigureAwait(false);
        player.Position = new Point(106, 53);
        this._plugIn.CharacterEnteringWorld(player, player.SelectedCharacter!);
        Assert.That(player.Position, Is.EqualTo(new Point(100, 50)));

        await this.RunAsync(restarted, 2).ConfigureAwait(false);
        Assert.That(player.MuHelper.StartedAtUtc, Is.Null, "the client may not know everything about its character yet");
        await this.RunAsync(restarted, 1).ConfigureAwait(false);

        Assert.That(player.Attributes![Stats.IsMuHelperActive], Is.EqualTo(1));
        Assert.That(player.MuHelper.StartedAtUtc, Is.EqualTo(startedAt).Within(TimeSpan.FromSeconds(1)));
        Assert.That(player.MuHelper.Origin, Is.EqualTo(new Point(100, 50)));
        Assert.That(player.Money, Is.EqualTo(HunterMoney), "the start was paid before the restart");
        Assert.That(GetStatusCalls(player), Is.EqualTo(new[] { "StopAsync", "StartAsync" }), "a client which started it by itself has to forget its place");

        await this.RunAsync(restarted, 10).ConfigureAwait(false);
        Assert.That(this._events.Cast<CharacterAfterRestartEvent>().Select(e => e.Outcome), Is.EqualTo(new[] { RestartOutcome.HuntingGoesOn }));
    }

    /// <summary>
    /// Tests that the MU Helper is started only once, so that the player can stop it.
    /// </summary>
    [Test]
    public async Task HelperCanBeStoppedAfterRestartAsync()
    {
        await this.StartHunterAsync().ConfigureAwait(false);
        await using var restarted = await this.RestartAsync().ConfigureAwait(false);
        var player = await CreateHunterAsync(restarted).ConfigureAwait(false);
        await this.RunAsync(restarted, 4).ConfigureAwait(false);
        Assert.That(player.MuHelper.StartedAtUtc, Is.Not.Null);

        await player.MuHelper.StopAsync().ConfigureAwait(false);
        await this.RunAsync(restarted, 100).ConfigureAwait(false);

        Assert.That(player.MuHelper.StartedAtUtc, Is.Null);
    }

    /// <summary>
    /// Tests that a helper which the player started and stopped after the restart isn't started again.
    /// </summary>
    [Test]
    public async Task HelperIsLeftToPlayerWhoWasFasterAsync()
    {
        await this.StartHunterAsync().ConfigureAwait(false);
        await using var restarted = await this.RestartAsync().ConfigureAwait(false);
        var player = await CreateHunterAsync(restarted).ConfigureAwait(false);
        await player.MuHelper.TryStartAsync().ConfigureAwait(false);
        await this.RunAsync(restarted, 1).ConfigureAwait(false);
        await player.MuHelper.StopAsync().ConfigureAwait(false);

        await this.RunAsync(restarted, 100).ConfigureAwait(false);

        Assert.That(player.MuHelper.StartedAtUtc, Is.Null);
    }

    /// <summary>
    /// Tests that the MU Helper stays off when it was off before, or when the character isn't at its hunting ground anymore.
    /// </summary>
    /// <param name="reason">The reason.</param>
    [TestCase("off before")]
    [TestCase("in the town")]
    [TestCase("on another map")]
    [TestCase("dead")]
    [TestCase("killed and respawned")]
    [TestCase("another character")]
    [TestCase("too late")]
    public async Task HelperStaysOffAfterRestartAsync(string reason)
    {
        var before = await this.StartHunterAsync().ConfigureAwait(false);
        if (reason == "off before")
        {
            await before.MuHelper.StopAsync().ConfigureAwait(false);
        }

        await using var restarted = await this.RestartAsync().ConfigureAwait(false);
        if (reason == "too late")
        {
            await this.RunAsync(restarted, 302).ConfigureAwait(false);
        }

        var player = await CreateHunterAsync(restarted).ConfigureAwait(false);
        switch (reason)
        {
            case "in the town":
                SetSafezone(player);
                break;
            case "on another map":
                player.CurrentMap!.Definition.Number = 7;
                break;
            case "dead":
                player.IsAlive = false;
                break;
            case "killed and respawned":
                await player.PlayerState.TryAdvanceToAsync(PlayerState.Dead).ConfigureAwait(false);
                player.IsAlive = false;
                await this.RunAsync(restarted, 4).ConfigureAwait(false);
                player.IsAlive = true;
                await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
                break;
            case "another character":
                player.SelectedCharacter!.Name = "Other";
                break;
            default:
                // Nothing else to prepare.
                break;
        }

        await this.RunAsync(restarted, 10).ConfigureAwait(false);
        player.CurrentMap!.Terrain.SafezoneMap[player.Position.X, player.Position.Y] = false;
        await this.RunAsync(restarted, 90).ConfigureAwait(false);

        Assert.That(player.MuHelper.StartedAtUtc, Is.Null);
        Assert.That(GetStatusCalls(player), Is.Empty);
    }

    /// <summary>
    /// Tests that the MU Helper isn't started for a player who takes over a character which was hunting without its player.
    /// </summary>
    [Test]
    public async Task HelperIsNotStartedAfterOfflineSessionAsync()
    {
        await this.WriteFileAsync("""[{"LoginName":"Hero-login","CharacterName":"Hero","IsHunting":true,"IsOffline":true}]""").ConfigureAwait(false);
        var player = await CreateHunterAsync(this._game).ConfigureAwait(false);

        await this.RunAsync(this._game, 100).ConfigureAwait(false);

        Assert.That(player.MuHelper.StartedAtUtc, Is.Null);
    }

    /// <summary>
    /// Tests that the kind of the session is saved.
    /// </summary>
    [Test]
    public async Task OfflineSessionIsSavedAsSuchAsync()
    {
        var offline = await PlayerTestHelper.CreateOfflineLevelingPlayerAsync(this._game).ConfigureAwait(false);
        offline.Account!.LoginName = "Hero-login";
        offline.SelectedCharacter!.Name = "Hero";
        await this._game.AddPlayerAsync(offline).ConfigureAwait(false);

        await this.RunAsync(this._game, 1).ConfigureAwait(false);

        Assert.That(await File.ReadAllTextAsync(this.FilePath).ConfigureAwait(false), Does.Contain("\"IsHunting\":true,\"IsOffline\":true"));
    }

    /// <summary>
    /// Tests that the MU Helper also goes on with a file of a version which didn't save the place and the time of the start yet.
    /// </summary>
    [Test]
    public async Task HelperGoesOnWithOldFileAsync()
    {
        await this.WriteFileAsync("""[{"LoginName":"Hero-login","CharacterName":"Hero","IsHunting":true},{"LoginName":"b","CharacterName":"Idle","IsHunting":false}]""").ConfigureAwait(false);
        var player = await CreateHunterAsync(this._game).ConfigureAwait(false);
        player.Position = new Point(106, 53);
        await this.RunAsync(this._game, 1).ConfigureAwait(false);
        this._plugIn.CharacterEnteringWorld(player, player.SelectedCharacter!);

        await this.RunAsync(this._game, 3).ConfigureAwait(false);

        Assert.That(player.MuHelper.StartedAtUtc, Is.EqualTo(DateTime.UtcNow).Within(TimeSpan.FromSeconds(10)));
        Assert.That(player.Position, Is.EqualTo(new Point(106, 53)));
        Assert.That(player.Money, Is.EqualTo(HunterMoney));
    }

    /// <summary>
    /// Tests that the MU Helper goes on, too, when the server is restarted again right after the character came back.
    /// </summary>
    [Test]
    public async Task HelperGoesOnAfterTwoRestartsAsync()
    {
        await this.StartHunterAsync().ConfigureAwait(false);
        await using var restarted = await this.RestartAsync().ConfigureAwait(false);
        await this.RunAsync(restarted, 5).ConfigureAwait(false);
        await CreateHunterAsync(restarted).ConfigureAwait(false);
        await this.RunAsync(restarted, 1).ConfigureAwait(false);

        // It crashes in this moment.
        restarted.StopPeriodicTasks();
        this._plugIn = this.CreatePlugIn();
        await using var restartedAgain = this.CreateGameServer();
        var player = await CreateHunterAsync(restartedAgain).ConfigureAwait(false);
        await this.RunAsync(restartedAgain, 4).ConfigureAwait(false);

        Assert.That(player.MuHelper.StartedAtUtc, Is.Not.Null);
    }

    /// <summary>
    /// Tests that a character isn't moved to a place where it doesn't belong.
    /// </summary>
    /// <param name="returns">If set to <c>true</c>, the MU Helper returns to the place of its start.</param>
    /// <param name="mapNumber">The number of the map on which the character enters the game.</param>
    /// <param name="x">The x-coordinate where it enters the game.</param>
    /// <param name="isPlaced">If set to <c>true</c>, it's moved to the place of the start.</param>
    [TestCase(true, 0, 110, true)]
    [TestCase(false, 0, 110, false)]
    [TestCase(true, 7, 110, false)]
    [TestCase(true, 0, 130, false)]
    public async Task CharacterIsPlacedAtHuntingGroundAsync(bool returns, short mapNumber, byte x, bool isPlaced)
    {
        var before = await CreateHunterAsync(this._game, returns).ConfigureAwait(false);
        before.Position = new Point(100, 50);
        await before.MuHelper.TryStartAsync().ConfigureAwait(false);
        await using var restarted = await this.RestartAsync().ConfigureAwait(false);
        await this.RunAsync(restarted, 1).ConfigureAwait(false);
        var player = await CreateHunterAsync(restarted).ConfigureAwait(false);
        player.CurrentMap!.Definition.Number = mapNumber;
        player.Position = new Point(x, 50);

        this._plugIn.CharacterEnteringWorld(player, player.SelectedCharacter!);

        Assert.That(player.Position, Is.EqualTo(new Point(isPlaced ? (byte)100 : x, 50)));
    }

    /// <summary>
    /// Tests that the maximum level is reported, each time the character reaches it, and that the message knows whether the next reset is possible.
    /// </summary>
    /// <param name="requiredLevel">The level which a reset needs; 0, if there are no resets.</param>
    /// <param name="resets">The resets of the character. The limit is 55.</param>
    /// <param name="canReset">If set to <c>true</c>, the next reset is possible.</param>
    [TestCase(400, 0, true)]
    [TestCase(400, 54, true)]
    [TestCase(400, 55, false)]
    [TestCase(401, 0, false)]
    [TestCase(0, 0, false)]
    public async Task MaximumLevelIsReportedAsync(int requiredLevel, int resets, bool canReset)
    {
        this._game.Configuration.MaximumLevel = 400;
        if (this._game.FeaturePlugIns.GetPlugIn<ResetFeaturePlugIn>() is not { } resetFeature)
        {
            resetFeature = new ResetFeaturePlugIn();
            this._game.FeaturePlugIns.AddPlugIn(resetFeature, true);
        }

        resetFeature.Configuration = requiredLevel > 0 ? new ResetConfiguration { RequiredLevel = requiredLevel, ResetLimit = 55 } : null;

        var player = await CreatePlayerAsync(this._game, "Hero").ConfigureAwait(false);
        player.Attributes![Stats.Resets] = resets;
        foreach (var level in new[] { 399, 400, 10, 400 })
        {
            player.Attributes[Stats.Level] = level;
            this._plugIn.CharacterLeveledUp(player);
        }

        Assert.That(this._events.Cast<CharacterReachedMaximumLevelEvent>().Select(e => (e.CharacterName, e.Level, e.CanReset)), Is.EqualTo(Enumerable.Repeat(("Hero", 400, canReset), 2)));
    }

    /// <summary>
    /// Tests that the maximum level of a bot isn't reported, because nobody waits for it.
    /// </summary>
    [Test]
    public async Task MaximumLevelOfBotIsNotReportedAsync()
    {
        this._game.Configuration.MaximumLevel = 400;
        var bot = await CreatePlayerAsync(this._game, "Hero").ConfigureAwait(false);
        bot.Account!.IsBot = true;
        bot.Attributes![Stats.Level] = 400;

        this._plugIn.CharacterLeveledUp(bot);

        Assert.That(this._events, Is.Empty);
    }

    private static IEnumerable<string> GetStatusCalls(Player player)
        => Mock.Get(player.ViewPlugIns.GetPlugIn<IMuHelperStatusUpdatePlugIn>()!).Invocations.Select(invocation => invocation.Method.Name);

    private static void SetSafezone(Player player)
        => player.CurrentMap!.Terrain.SafezoneMap[player.Position.X, player.Position.Y] = true;

    private static async Task<Player> CreateHunterAsync(GameServerContext game, bool returnsToOrigin = true)
    {
        var player = await CreatePlayerAsync(game, "Hero").ConfigureAwait(false);
        player.Attributes![Stats.Level] = 100;
        player.Money = HunterMoney;
        player.MuHelperSettings = Mock.Of<IMuHelperSettings>(settings => settings.ReturnToOriginalPosition == returnsToOrigin);
        return player;
    }

    private async Task<Player> StartHunterAsync()
    {
        var player = await CreateHunterAsync(this._game).ConfigureAwait(false);
        Assert.That(await player.MuHelper.TryStartAsync().ConfigureAwait(false), Is.True);
        return player;
    }

    private Task WriteFileAsync(string content)
    {
        Directory.CreateDirectory(this._directory);
        return File.WriteAllTextAsync(this.FilePath, content);
    }

    private static async Task<Player> CreatePlayerAsync(GameServerContext game, string characterName, bool isHunting = false)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        game.PlayersByCharacterName.TryRemove(player.SelectedCharacter!.Name, out _);
        player.SelectedCharacter!.Name = characterName;
        player.Account!.LoginName = characterName + "-login";
        await game.AddPlayerAsync(player).ConfigureAwait(false);
        if (isHunting)
        {
            player.Attributes!.AddElement(new ConstantElement(1), Stats.IsMuHelperActive);
        }

        return player;
    }

    /// <summary>
    /// Runs the plugin every second.
    /// </summary>
    private async Task RunAsync(GameServerContext game, int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            this._time.Advance(TimeSpan.FromSeconds(1));
            await this._plugIn.ExecuteTaskAsync(game).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Restarts the server: the periodic tasks stop first, then the players are disconnected.
    /// </summary>
    private async Task<GameServerContext> RestartAsync(GameServerContext? running = null)
    {
        var game = running ?? this._game;
        await this.RunAsync(game, 6).ConfigureAwait(false);
        game.StopPeriodicTasks();
        foreach (var player in await game.GetPlayersAsync().ConfigureAwait(false))
        {
            await player.DisconnectAsync().ConfigureAwait(false);
        }

        await this.RunAsync(game, 6).ConfigureAwait(false);
        this._plugIn = this.CreatePlugIn();
        return this.CreateGameServer();
    }

    private CharacterNotificationsPlugIn CreatePlugIn() => new()
    {
        Configuration = new CharacterNotificationsConfiguration { DirectoryPath = this._directory },
        TimeProvider = this._time,
    };

    private GameServerContext CreateGameServer()
    {
        var context = LoginTestSetup.CreateGameServerContext(new InMemoryPersistenceContextProvider(), new Mock<ILoginServer>().Object);
        Mock.Get(context.EventPublisher)
            .Setup(p => p.GameEventAsync(It.IsAny<GameEvent>()))
            .Callback<GameEvent>(e =>
            {
                if (e is CharacterDiedEvent or CharacterAfterRestartEvent or CharacterReachedMaximumLevelEvent)
                {
                    this._events.Add(e);
                }
            })
            .Returns(ValueTask.CompletedTask);
        return context;
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => this._now;

        /// <summary>
        /// Lets time pass.
        /// </summary>
        /// <param name="time">The time.</param>
        public void Advance(TimeSpan time) => this._now += time;
    }
}
