// <copyright file="OfflineLevelingRestartTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.Offline;

using System.IO;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MuHelper;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests that the offline leveling (<c>/offlevel</c>) goes on after a restart of the server, see <see cref="OfflineSessionPersistence"/>.
/// </summary>
[TestFixture]
public class OfflineLevelingRestartTests
{
    private const string LoginName = "hunter01";
    private const string CharacterName = "Hunter";
    private const int Money = 5_000_000;

    private string _directory = null!;
    private OfflineLevelingChatCommandPlugIn _plugIn = null!;
    private GameContext _game = null!;

    /// <summary>Creates a game context and the plugin with an own directory.</summary>
    [SetUp]
    public void SetUp()
    {
        this._directory = Path.Combine(Path.GetTempPath(), "openmu-offline-leveling-" + Guid.NewGuid().ToString("N"));
        this._plugIn = this.CreatePlugIn();
        this._game = (GameContext)GameContextTestHelper.CreateGameContext();
    }

    /// <summary>Deletes the files and stops the timers.</summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        await this._game.DisposeAsync().ConfigureAwait(false);
        if (Directory.Exists(this._directory))
        {
            Directory.Delete(this._directory, true);
        }
    }

    /// <summary>Without saved settings of the MU Helper, the character would only stand there and pay: it doesn't start, and the player learns why.</summary>
    [Test]
    public async Task DoesNotStartWithoutHelperSettingsAsync()
    {
        var player = await CreateHunterAsync(this._game).ConfigureAwait(false);

        await this._plugIn.HandleCommandAsync(player, "/offlevel").ConfigureAwait(false);

        Assert.That(this._game.OfflinePlayerManager.TryGetPlayer(LoginName, out _), Is.False);
        Assert.That(player.Money, Is.EqualTo(Money));
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!).Verify(v => v!.ShowMessageAsync(It.Is<string>(m => m.Contains("MU Helper settings")), MessageType.BlueNormal), Times.Once);
    }

    /// <summary>The character hunts on after a restart: around the same place, with the same time limit and without paying the start again.</summary>
    [Test]
    public async Task GoesOnAfterRestartAsync()
    {
        var session = await this.StartSessionAsync().ConfigureAwait(false);
        var startedAt = DateTime.UtcNow.AddHours(-1);
        var origin = new Point(123, 45);
        session.StartTimestamp = startedAt;
        session.HuntingOrigin = origin;
        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);

        // The shutdown stops the periodic tasks and disconnects the players. A run which is late must not remove the session from the file.
        this._game.StopPeriodicTasks();
        await session.DisconnectAsync().ConfigureAwait(false);
        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);

        var loginServer = new LoginServer.LoginServer();
        await using (var restarted = await CreateGameServerAsync(loginServer).ConfigureAwait(false))
        {
            var plugIn = this.CreatePlugIn();
            await plugIn.ExecuteTaskAsync(restarted).ConfigureAwait(false);

            Assert.That(restarted.OfflinePlayerManager.TryGetPlayer(LoginName, out var player), Is.True);
            Assert.That(player, Is.Not.InstanceOf<OfflineStorePlayer>());
            Assert.That(player!.PlayerState.CurrentState, Is.EqualTo(PlayerState.EnteredWorld));
            Assert.That(player.StartTimestamp, Is.EqualTo(startedAt));
            Assert.That(player.HuntingOrigin, Is.EqualTo(origin));
            Assert.That(player.Money, Is.EqualTo(Money));
            Assert.That(await loginServer.TryLoginAsync(LoginName, 1).ConfigureAwait(false), Is.False, "the session holds the account");

            await plugIn.ExecuteTaskAsync(restarted).ConfigureAwait(false);
            Assert.That(await this.ReadFileAsync().ConfigureAwait(false), Does.Contain(LoginName), "it goes on after the next restart, too");

            await restarted.OfflinePlayerManager.StopAsync(LoginName).ConfigureAwait(false);
            Assert.That(await loginServer.TryLoginAsync(LoginName, 1).ConfigureAwait(false), Is.True, "the account is free again");
            await plugIn.ExecuteTaskAsync(restarted).ConfigureAwait(false);
        }

        await using var restartedAgain = await CreateGameServerAsync(new LoginServer.LoginServer()).ConfigureAwait(false);
        await this.CreatePlugIn().ExecuteTaskAsync(restartedAgain).ConfigureAwait(false);
        Assert.That(restartedAgain.OfflinePlayerManager.IsActive(LoginName), Is.False);
    }

    /// <summary>The character doesn't come back when its owner plays already, got banned, or when it would enter the game on another map.</summary>
    /// <param name="isOwnerLoggedIn">If set to <c>true</c>, the owner plays already.</param>
    /// <param name="state">The state of the account.</param>
    /// <param name="mapNumber">The number of the map on which the character enters the game.</param>
    [TestCase(true, AccountState.Normal, 0)]
    [TestCase(false, AccountState.Banned, 0)]
    [TestCase(false, AccountState.TemporarilyBanned, 0)]
    [TestCase(false, AccountState.Normal, 7)]
    public async Task DoesNotComeBackAsync(bool isOwnerLoggedIn, AccountState state, short mapNumber)
    {
        await this.StartSessionAsync().ConfigureAwait(false);
        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);

        var loginServer = new LoginServer.LoginServer();
        await using var restarted = await CreateGameServerAsync(loginServer, state, mapNumber).ConfigureAwait(false);
        if (isOwnerLoggedIn)
        {
            Assert.That(await loginServer.TryLoginAsync(LoginName, 0).ConfigureAwait(false), Is.True);
        }

        await this.CreatePlugIn().ExecuteTaskAsync(restarted).ConfigureAwait(false);

        Assert.That(restarted.OfflinePlayerManager.IsActive(LoginName), Is.False);
        Assert.That(await restarted.GetPlayersAsync().ConfigureAwait(false), Is.Empty);
        Assert.That(await loginServer.TryLoginAsync(LoginName, 1).ConfigureAwait(false), Is.EqualTo(!isOwnerLoggedIn));
    }

    /// <summary>A session whose time is over ends right after the restart, like without one.</summary>
    [Test]
    public async Task EndsWhenTimeIsOverAsync()
    {
        (await this.StartSessionAsync().ConfigureAwait(false)).StartTimestamp = DateTime.UtcNow.AddDays(-30);
        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);
        this._game.StopPeriodicTasks();

        await using var restarted = await CreateGameServerAsync(new LoginServer.LoginServer()).ConfigureAwait(false);
        restarted.FeaturePlugIns.AddPlugIn(new GameLogic.MuHelper.MuHelperFeaturePlugIn { Configuration = new() { MaximumOfflineSessionDuration = TimeSpan.FromHours(9) } }, true);
        await this.CreatePlugIn().ExecuteTaskAsync(restarted).ConfigureAwait(false);

        Assert.That(() => restarted.OfflinePlayerManager.IsActive(LoginName), Is.False.After(5000, 50));
    }

    /// <summary>A character which died or got disconnected isn't in the file anymore.</summary>
    /// <param name="isDead">If set to <c>true</c>, the character died; otherwise it got disconnected.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async Task EndedSessionIsNotSavedAsync(bool isDead)
    {
        var session = await this.StartSessionAsync().ConfigureAwait(false);
        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);
        Assert.That(await this.ReadFileAsync().ConfigureAwait(false), Does.Contain(LoginName));

        if (isDead)
        {
            session.IsAlive = false;
        }
        else
        {
            await session.DisconnectAsync().ConfigureAwait(false);
        }

        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);
        Assert.That(await this.ReadFileAsync().ConfigureAwait(false), Is.EqualTo("[]"));
    }

    /// <summary>The offline stores have their own file, so a hunting character doesn't come back as a store or the other way round.</summary>
    [Test]
    public async Task StoresAreSeparateAsync()
    {
        await this.StartSessionAsync().ConfigureAwait(false);
        var stores = new OfflineStorePlugIn { Configuration = new OfflineStoreConfiguration { DirectoryPath = this._directory } };
        await stores.ExecuteTaskAsync(this._game).ConfigureAwait(false);
        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);

        Assert.That(Directory.GetFiles(this._directory).Select(Path.GetFileName), Is.EqualTo(new[] { "offline-leveling-0.json" }));
    }

    /// <summary>Without a directory, nothing is saved and the sessions end with the restart, like before.</summary>
    [Test]
    public async Task NothingIsSavedWithoutDirectoryAsync()
    {
        this._plugIn.Configuration!.DirectoryPath = string.Empty;
        await this.StartSessionAsync().ConfigureAwait(false);

        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);

        Assert.That(this._game.OfflinePlayerManager.IsActive(LoginName), Is.True);
        Assert.That(Directory.Exists(this._directory), Is.False);
    }

    /// <summary>A damaged file doesn't stop the saving of the new sessions.</summary>
    [Test]
    public async Task DamagedFileIsReplacedAsync()
    {
        Directory.CreateDirectory(this._directory);
        await File.WriteAllTextAsync(this.FilePath, "[{\"LoginName\":").ConfigureAwait(false);
        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);
        await this.StartSessionAsync().ConfigureAwait(false);

        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);

        Assert.That(await this.ReadFileAsync().ConfigureAwait(false), Does.Contain(LoginName));
    }

    private static async Task<GameServerContext> CreateGameServerAsync(ILoginServer loginServer, AccountState state = AccountState.Normal, short mapNumber = 0)
    {
        var context = LoginTestSetup.CreateGameServerContext(new InMemoryPersistenceContextProvider(), loginServer);
        context.Configuration.Maps.First().Number = mapNumber;
        await SaveHunterAsync(context, state).ConfigureAwait(false);
        return context;
    }

    /// <summary>Saves the account of the hunter with its character.</summary>
    private static async Task<Character> SaveHunterAsync(IGameContext gameContext, AccountState state)
    {
        using var context = gameContext.PersistenceContextProvider.CreateNewPlayerContext(gameContext.Configuration);
        var account = context.CreateNew<Account>();
        account.LoginName = LoginName;
        account.State = state;
        var character = context.CreateNew<Character>();
        character.Name = CharacterName;
        character.CharacterClass = context.CreateNew<CharacterClass>();
        character.CharacterClass.HomeMap = gameContext.Configuration.Maps.First();
        character.CurrentMap = character.CharacterClass.HomeMap;
        character.Inventory = context.CreateNew<ItemStorage>();
        character.Inventory.Money = Money;
        account.Characters.Add(character);
        await context.SaveChangesAsync().ConfigureAwait(false);
        return character;
    }

    private static async Task<Player> CreateHunterAsync(GameContext game)
    {
        var character = await SaveHunterAsync(game, AccountState.Normal).ConfigureAwait(false);
        var player = await PlayerTestHelper.CreatePlayerAsync(game, character).ConfigureAwait(false);
        player.Account!.LoginName = LoginName;
        player.Attributes!.AddElement(new ConstantElement(1), Stats.IsMuHelperActive);
        return player;
    }

    private string FilePath => Path.Combine(this._directory, "offline-leveling-0.json");

    private Task<string> ReadFileAsync() => File.ReadAllTextAsync(this.FilePath);

    private OfflineLevelingChatCommandPlugIn CreatePlugIn() => new() { Configuration = new OfflineLevelingConfiguration { DirectoryPath = this._directory } };

    private async Task<OfflinePlayer> StartSessionAsync()
    {
        var player = await CreateHunterAsync(this._game).ConfigureAwait(false);
        player.MuHelperSettings = new Mock<IMuHelperSettings>().Object;

        await this._plugIn.HandleCommandAsync(player, "/offlevel").ConfigureAwait(false);

        Assert.That(this._game.OfflinePlayerManager.TryGetPlayer(LoginName, out var session), Is.True);
        return session!;
    }
}
