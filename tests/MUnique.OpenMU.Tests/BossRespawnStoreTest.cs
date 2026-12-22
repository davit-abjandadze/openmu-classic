// <copyright file="BossRespawnStoreTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests for the <see cref="BossRespawnStore"/>: killed bosses stay dead over a restart of the server.
/// A restart is simulated by a new game context with the same configuration.
/// </summary>
[TestFixture]
public class BossRespawnStoreTest
{
    private const short HydraNumber = 49;

    private static readonly TimeSpan RespawnDelay = TimeSpan.FromMinutes(70);

    private readonly List<GameServerContext> _gameContexts = new();
    private DirectoryInfo _directory = null!;
    private GameConfiguration _configuration = null!;
    private BasicModel.MonsterDefinition _boss = null!;
    private BasicModel.MonsterSpawnArea _spawnArea = null!;

    private string FilePath => Path.Combine(this._directory.FullName, "boss-respawns-1.json");

    /// <summary>
    /// Creates a game configuration with a map which has two bosses.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._directory = Directory.CreateTempSubdirectory();
        this._configuration = PlayerTestHelper.CreateGameConfiguration();
        var map = this._configuration.Maps.Single(m => m.Number == 0);
        map.Name = "Atlans";
        this._boss = new BasicModel.MonsterDefinition
        {
            Id = Guid.NewGuid(),
            Number = HydraNumber,
            Designation = "Hydra",
            RespawnDelay = RespawnDelay,
        };
        this._spawnArea = new BasicModel.MonsterSpawnArea
        {
            Id = Guid.NewGuid(),
            MonsterDefinition = this._boss,
            GameMap = map,
            X1 = 100,
            Y1 = 110,
            X2 = 100,
            Y2 = 110,
            Quantity = 2,
            SpawnTrigger = SpawnTrigger.Automatic,
            MaximumHealthOverride = 1,
        };
        map.MonsterSpawns.Add(this._spawnArea);
    }

    /// <summary>
    /// Disposes the created game contexts and deletes the saved files.
    /// </summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        foreach (var gameContext in this._gameContexts)
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }

        this._gameContexts.Clear();
        this._directory.Delete(true);
    }

    /// <summary>
    /// A killed boss is still dead after a restart and waits for the rest of its respawn time, while the other one is alive.
    /// </summary>
    [Test]
    public async Task KilledBossStaysDeadAfterRestartAsync()
    {
        var (_, killedAt) = await this.KillFirstBossAsync().ConfigureAwait(false);

        var (restarted, plugIn) = this.StartServer();

        // Before the first player enters the map.
        AssertOneOfTwoIsDead(await plugIn.GetBossStatusesAsync(restarted).ConfigureAwait(false), killedAt);

        var map = await restarted.GetMapAsync(0).ConfigureAwait(false);
        AssertOneOfTwoIsDead(await plugIn.GetBossStatusesAsync(restarted).ConfigureAwait(false), killedAt);
        var bosses = GetBosses(map!);
        Assert.That(bosses.Select(b => b.IsAlive), Is.EqualTo(new[] { false, true }));
        Assert.That(bosses[0].Health, Is.Zero);

        var deadMarker = plugIn.GetMarkers(map!).Single(m => !m.IsAlive);
        Assert.That(deadMarker.Position, Is.EqualTo(new Point(100, 110)));
    }

    /// <summary>
    /// A boss which is still dead after a restart can't be killed again for its drops.
    /// </summary>
    [Test]
    public async Task DeadBossCannotBeKilledAfterRestartAsync()
    {
        await this.KillFirstBossAsync().ConfigureAwait(false);
        var saved = await File.ReadAllTextAsync(this.FilePath).ConfigureAwait(false);

        var (restarted, _) = this.StartServer();
        var player = await PlayerTestHelper.CreatePlayerAsync(restarted).ConfigureAwait(false);
        var dead = GetBosses((await restarted.GetMapAsync(0).ConfigureAwait(false))!)[0];
        var died = false;
        dead.Died += (_, _) => died = true;
        await dead.ApplyPoisonDamageAsync(player, 10).ConfigureAwait(false);

        Assert.That(died, Is.False);
        Assert.That(await File.ReadAllTextAsync(this.FilePath).ConfigureAwait(false), Is.EqualTo(saved));
    }

    /// <summary>
    /// The dead boss respawns when the rest of its respawn time is over, and can be killed again with the full delay.
    /// </summary>
    [Test]
    public async Task DeadBossRespawnsAtItsTimeAsync()
    {
        await this.WriteFileAsync(DateTime.UtcNow.AddSeconds(2)).ConfigureAwait(false);
        var (gameContext, plugIn) = this.StartServer();
        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        var map = (await gameContext.GetMapAsync(0).ConfigureAwait(false))!;
        var boss = GetBosses(map)[0];
        Assert.That(boss.IsAlive, Is.False);

        Assert.That(() => boss.IsAlive, Is.True.After(10_000, 50));

        Assert.That(boss.Health, Is.EqualTo(1));
        Assert.That(GetBosses(map), Has.Count.EqualTo(2), "It must not be on the map twice.");
        Assert.That(plugIn.GetMarkers(map).Count(m => m.IsAlive), Is.EqualTo(2));

        await boss.ApplyPoisonDamageAsync(player, 10).ConfigureAwait(false);
        var (restarted, restartedPlugIn) = this.StartServer();
        AssertOneOfTwoIsDead(await restartedPlugIn.GetBossStatusesAsync(restarted).ConfigureAwait(false), DateTime.UtcNow);
    }

    /// <summary>
    /// A boss spawns as usual, if its respawn time passed while the server was stopped.
    /// </summary>
    [Test]
    public async Task BossIsAliveWhenItsTimePassedAsync()
    {
        await this.WriteFileAsync(DateTime.UtcNow.AddMinutes(-1)).ConfigureAwait(false);

        await this.AssertAllAliveAfterStartAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// A file which can't be read doesn't prevent the bosses from spawning, and the next kill is saved again.
    /// </summary>
    [Test]
    public async Task UnreadableFileIsIgnoredAsync()
    {
        await File.WriteAllTextAsync(this.FilePath, "[{").ConfigureAwait(false);

        await this.AssertAllAliveAfterStartAsync().ConfigureAwait(false);
        var (_, killedAt) = await this.KillFirstBossAsync().ConfigureAwait(false);
        var (restarted, plugIn) = this.StartServer();
        AssertOneOfTwoIsDead(await plugIn.GetBossStatusesAsync(restarted).ConfigureAwait(false), killedAt);
    }

    /// <summary>
    /// The remaining time is never longer than the respawn delay, e.g. when the delay got reduced or the clock was changed.
    /// </summary>
    [Test]
    public async Task RemainingTimeIsLimitedToTheRespawnDelayAsync()
    {
        await this.WriteFileAsync(DateTime.UtcNow.AddDays(30)).ConfigureAwait(false);
        var (gameContext, plugIn) = this.StartServer();

        Assert.That(plugIn.GetRespawnStore(gameContext)!.GetRemainingTime(this._spawnArea, 0), Is.EqualTo(RespawnDelay));
    }

    /// <summary>
    /// Another monster which got configured for the same spawn area isn't affected.
    /// </summary>
    [Test]
    public async Task OtherMonsterInSameSpawnAreaIsAliveAsync()
    {
        await this.KillFirstBossAsync().ConfigureAwait(false);
        this._boss.Number = 38;

        await this.AssertAllAliveAfterStartAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// The bosses of each game server are independent.
    /// </summary>
    [Test]
    public async Task OtherServerIsNotAffectedAsync()
    {
        await this.KillFirstBossAsync().ConfigureAwait(false);

        await this.AssertAllAliveAfterStartAsync(2).ConfigureAwait(false);
    }

    /// <summary>
    /// The kills of common monsters, which respawn soon, aren't saved.
    /// </summary>
    [Test]
    public async Task CommonMonsterIsNotSavedAsync()
    {
        this._boss.RespawnDelay = TimeSpan.FromSeconds(10);

        await this.KillFirstBossAsync().ConfigureAwait(false);

        Assert.That(this._directory.GetFiles(), Is.Empty);
    }

    /// <summary>
    /// Bosses which are killed at the same time are all saved, and the times which passed are removed from the file.
    /// </summary>
    [Test]
    public async Task ParallelKillsAreSavedAsync()
    {
        await this.WriteFileAsync(DateTime.UtcNow.AddMinutes(-1), Guid.NewGuid()).ConfigureAwait(false);
        var (gameContext, _) = this.StartServer();
        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        var bosses = GetBosses((await gameContext.GetMapAsync(0).ConfigureAwait(false))!);

        await Task.WhenAll(bosses.Select(b => Task.Run(async () => await b.ApplyPoisonDamageAsync(player, 10).ConfigureAwait(false)))).ConfigureAwait(false);

        var saved = JsonSerializer.Deserialize<BossRespawnStore.SavedRespawn[]>(await File.ReadAllTextAsync(this.FilePath).ConfigureAwait(false))!;
        Assert.That(saved.Select(s => s.SpawnIndex), Is.EquivalentTo(new[] { 0, 1 }));
        Assert.That(saved.Select(s => s.SpawnAreaId), Is.All.EqualTo(this._spawnArea.Id));
        Assert.That(this._directory.GetFiles(), Has.Length.EqualTo(1), "The temporary file must not stay.");
    }

    private static List<Monster> GetBosses(GameMap map)
        => map.GetNpcsInRange(new Point(128, 128), byte.MaxValue).OfType<Monster>().OrderBy(m => m.SpawnIndex).ToList();

    private static void AssertOneOfTwoIsDead(IReadOnlyList<BossStatus> statuses, DateTime killedAt)
    {
        Assert.That(statuses, Has.Count.EqualTo(2));
        Assert.That(statuses.Count(s => s.IsAlive), Is.EqualTo(1));
        var dead = statuses.Single(s => !s.IsAlive);
        Assert.That(dead.Name, Is.EqualTo("Hydra"));
        Assert.That(DateTime.UtcNow + dead.RespawnIn, Is.EqualTo(killedAt + RespawnDelay).Within(TimeSpan.FromSeconds(5)));
    }

    private async Task AssertAllAliveAfterStartAsync(byte serverId = 1)
    {
        var (gameContext, plugIn) = this.StartServer(serverId);
        Assert.That((await plugIn.GetBossStatusesAsync(gameContext).ConfigureAwait(false)).Select(s => s.IsAlive), Is.All.True);

        var map = await gameContext.GetMapAsync(0).ConfigureAwait(false);
        var bosses = GetBosses(map!);
        Assert.That(bosses, Has.Count.EqualTo(2));
        Assert.That(bosses.Select(b => b.IsAlive), Is.All.True);
    }

    private async ValueTask<(GameServerContext GameContext, DateTime KilledAt)> KillFirstBossAsync()
    {
        var (gameContext, _) = this.StartServer();
        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        var boss = GetBosses((await gameContext.GetMapAsync(0).ConfigureAwait(false))!)[0];
        await boss.ApplyPoisonDamageAsync(player, 10).ConfigureAwait(false);
        Assert.That(boss.IsAlive, Is.False);
        return (gameContext, DateTime.UtcNow);
    }

    private async ValueTask WriteFileAsync(DateTime respawnAt, Guid? spawnAreaId = null)
    {
        BossRespawnStore.SavedRespawn[] saved = [new(spawnAreaId ?? this._spawnArea.Id, 0, HydraNumber, "Hydra", respawnAt)];
        await File.WriteAllTextAsync(this.FilePath, JsonSerializer.Serialize(saved)).ConfigureAwait(false);
    }

    private (GameServerContext GameContext, BossMapMarkersPlugIn PlugIn) StartServer(byte serverId = 1)
    {
        var plugInManager = GameContextTestHelper.CreatePlugInManager();
        var mapInitializer = new MapInitializer(this._configuration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var gameContext = new GameServerContext(
            new BasicModel.GameServerDefinition
            {
                ServerID = serverId,
                GameConfiguration = this._configuration,
                ServerConfiguration = new BasicModel.GameServerConfiguration(),
            },
            new Mock<IGuildServer>().Object,
            new Mock<IEventPublisher>().Object,
            new Mock<ILoginServer>().Object,
            new Mock<IFriendServer>().Object,
            new InMemoryPersistenceContextProvider(),
            mapInitializer,
            NullLoggerFactory.Instance,
            plugInManager,
            NullDropGenerator.Instance,
            new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;

        // Nothing should run in the background, which could affect other tests.
        gameContext.StopPeriodicTasks();
        this._gameContexts.Add(gameContext);

        var plugIn = BossMapMarkersPlugIn.GetActive(gameContext)!;
        plugIn.Configuration = new BossMapMarkersConfiguration { RespawnTimesDirectoryPath = this._directory.FullName };
        return (gameContext, plugIn);
    }
}
