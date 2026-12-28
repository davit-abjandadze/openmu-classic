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
using MUnique.OpenMU.GameLogic.PlugIns.CharacterNotifications;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests for the <see cref="CharacterNotificationsPlugIn"/>.
/// </summary>
[TestFixture]
public class CharacterNotificationsPlugInTest
{
    private readonly List<GameEvent> _events = [];
    private readonly ManualTimeProvider _time = new();
    private string _directory = null!;
    private GameServerContext _game = null!;
    private CharacterNotificationsPlugIn _plugIn = null!;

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

        await CreatePlayerAsync(restarted, "Hero", isHunting).ConfigureAwait(false);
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
                if (e is CharacterDiedEvent or CharacterAfterRestartEvent)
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
