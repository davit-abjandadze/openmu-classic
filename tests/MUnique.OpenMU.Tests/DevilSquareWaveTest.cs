// <copyright file="DevilSquareWaveTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlayerActions.MiniGames;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests that the monsters of an ended wave leave the Devil Square, with the monsters and the map of the classic data.
/// </summary>
[TestFixture]
public class DevilSquareWaveTest
{
    private const byte FirstWave = 1;
    private const byte SecondWave = 2;
    private const int MonstersPerWave = 2 * ClassicEvents.DevilSquareMonsterQuantity;

    private static readonly TimeSpan FirstWaveDuration = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private GameConfiguration _configuration = null!;
    private GameContext _gameContext = null!;
    private MapInitializer _mapInitializer = null!;

    /// <summary>
    /// Creates the classic data and a game context, once for all tests.
    /// </summary>
    /// <returns>The task.</returns>
    [OneTimeSetUp]
    public async Task CreateGameContextAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        await new ClassicDataInitialization(contextProvider, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);
        using var context = contextProvider.CreateNewContext();
        this._configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).Single();
        this._mapInitializer = new MapInitializer(this._configuration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        this._gameContext = new GameContext(this._configuration, contextProvider, this._mapInitializer, NullLoggerFactory.Instance, new PlugInManager(null, NullLoggerFactory.Instance, null, null), NullDropGenerator.Instance, new ConfigurationChangeMediator());
        this._gameContext.StopPeriodicTasks();
        this._mapInitializer.PlugInManager = this._gameContext.PlugInManager;
        this._mapInitializer.PathFinderPool = this._gameContext.PathFinderPool;
    }

    /// <summary>
    /// Disposes the game context.
    /// </summary>
    /// <returns>The task.</returns>
    [OneTimeTearDown]
    public async Task DisposeGameContextAsync()
    {
        await this._gameContext.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Tests that only the monsters of the second wave are in the square after the first one ended, when nobody killed anything.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task MonstersOfEndedWaveLeaveTheSquareAsync()
    {
        var definition = this._configuration.MiniGameDefinitions.First(d => d.Type == MiniGameType.DevilSquare && d.GameLevel == 1);
        var firstWave = definition.SpawnWaves.First(w => w.WaveNumber == FirstWave);
        var secondWave = definition.SpawnWaves.First(w => w.WaveNumber == SecondWave);
        var (endOfFirst, startOfSecond) = (firstWave.EndTime, secondWave.StartTime);
        var enterDuration = definition.EnterDuration;
        firstWave.EndTime = FirstWaveDuration;
        secondWave.StartTime = FirstWaveDuration;
        definition.EnterDuration = TimeSpan.Zero;
        var game = new DevilSquareContext(new MiniGameMapKey(0, 1, string.Empty), definition, this._gameContext, this._mapInitializer);
        try
        {
            var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
            player.IsAlive = true; // Only living players count, otherwise the game does not start.
            Assert.That(await game.TryEnterAsync(player).ConfigureAwait(false), Is.EqualTo(EnterResult.Success));
            game.EnsureGameLoopRunning();

            await WaitUntilAsync(() =>
            {
                game.SkipCurrentWait(); // of the entrance and the countdown
                return game.State == MiniGameState.Playing;
            }).ConfigureAwait(false);
            await WaitUntilAsync(() => MonstersOf(game, FirstWave).Count == MonstersPerWave).ConfigureAwait(false);
            var firstMonsters = MonstersOf(game, FirstWave);

            await WaitUntilAsync(() => MonstersOf(game, SecondWave).Count == MonstersPerWave && MonstersOf(game, FirstWave).Count == 0).ConfigureAwait(false);

            Assert.Multiple(() =>
            {
                Assert.That(game.IsSpawnWaveActive(FirstWave), Is.False);
                Assert.That(game.IsSpawnWaveActive(SecondWave), Is.True);
                Assert.That(firstMonsters.All(m => m.IsDisposed), Is.True, "The monsters of the first wave are gone for good.");
                Assert.That(MonstersOf(game, SecondWave).All(m => m.IsAlive), Is.True);
            });
        }
        finally
        {
            await game.DisposeAsync().ConfigureAwait(false);
            (firstWave.EndTime, secondWave.StartTime) = (endOfFirst, startOfSecond);
            definition.EnterDuration = enterDuration;
        }
    }

    /// <summary>
    /// Tests that the end of a wave neither removes the monsters of another wave nor a killed monster, which removes itself later.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OnlyLivingMonstersOfTheWaveAreRemovedAsync()
    {
        var map = await this.CreateSquareAsync(FirstWave, SecondWave).ConfigureAwait(false);
        var killed = MonstersOf(map, FirstWave)[0];
        killed.SetKilled();

        await map.RemoveMonstersOfWaveAsync(FirstWave).ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(MonstersOf(map, FirstWave), Is.EqualTo(new[] { killed }));
            Assert.That(killed.IsDisposed, Is.False);
            Assert.That(MonstersOf(map, SecondWave), Has.Count.EqualTo(MonstersPerWave));
        });
    }

    /// <summary>
    /// Tests that a monster which is removed twice, e.g. because it's killed in the moment in which its wave ends,
    /// doesn't take the monster with it which got its identifier in the meantime.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task SecondRemovalDoesNotTouchTheNextMonsterAsync()
    {
        var map = await this.CreateSquareAsync(FirstWave).ConfigureAwait(false);
        var removed = MonstersOf(map, FirstWave);
        await map.RemoveMonstersOfWaveAsync(FirstWave).ConfigureAwait(false);
        await this._mapInitializer.InitializeNpcsOnWaveStartAsync(map, ActiveWaves(), SecondWave).ConfigureAwait(false);
        var usedAgain = MonstersOf(map, SecondWave).Select(m => m.Id).Intersect(removed.Select(m => m.Id)).Count();
        Assume.That(usedAgain, Is.GreaterThan(0), "The identifiers are used again.");

        foreach (var monster in removed)
        {
            await monster.RemoveFromMapAndDisposeAsync().ConfigureAwait(false);
        }

        Assert.That(MonstersOf(map, SecondWave), Has.Count.EqualTo(MonstersPerWave));
    }

    /// <summary>
    /// Tests that a monster which was killed shortly before the end of its wave doesn't come back.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task KilledMonsterDoesNotReturnAfterItsWaveAsync()
    {
        var activeWaves = new Mock<IEventStateProvider>();
        activeWaves.Setup(p => p.IsSpawnWaveActive(It.IsAny<byte>())).Returns(true);
        var map = this._mapInitializer.CreateGameMap(this.GetSquare());
        await this._mapInitializer.InitializeNpcsOnWaveStartAsync(map, activeWaves.Object, FirstWave).ConfigureAwait(false);
        var killed = MonstersOf(map, FirstWave)[0];
        killed.SetKilled();
        killed.RespawnAfter(TimeSpan.FromMilliseconds(200));

        activeWaves.Setup(p => p.IsSpawnWaveActive(It.IsAny<byte>())).Returns(false);
        await map.RemoveMonstersOfWaveAsync(FirstWave).ConfigureAwait(false);

        await WaitUntilAsync(() => MonstersOf(map, FirstWave).Count == 0).ConfigureAwait(false);
        Assert.That(killed.IsDisposed, Is.True);
    }

    private static IEventStateProvider ActiveWaves()
    {
        var provider = new Mock<IEventStateProvider>();
        provider.Setup(p => p.IsSpawnWaveActive(It.IsAny<byte>())).Returns(true);
        return provider.Object;
    }

    private static List<AttackableNpcBase> MonstersOf(MiniGameContext game, byte wave) => MonstersOf(game.Map, wave);

    private static List<AttackableNpcBase> MonstersOf(GameMap map, byte wave)
    {
        return map.GetNpcsInRange(new(128, 128), byte.MaxValue)
            .OfType<AttackableNpcBase>()
            .Where(m => m.SpawnArea.WaveNumber == wave)
            .Distinct()
            .ToList();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.Add(Timeout);
        while (!condition())
        {
            Assert.That(DateTime.UtcNow, Is.LessThan(deadline), "The condition wasn't met in time.");
            await Task.Delay(50).ConfigureAwait(false);
        }
    }

    private GameMapDefinition GetSquare()
    {
        return this._configuration.MiniGameDefinitions.First(d => d.Type == MiniGameType.DevilSquare && d.GameLevel == 1).Entrance!.Map!;
    }

    private async Task<GameMap> CreateSquareAsync(params byte[] waves)
    {
        var map = this._mapInitializer.CreateGameMap(this.GetSquare());
        foreach (var wave in waves)
        {
            await this._mapInitializer.InitializeNpcsOnWaveStartAsync(map, ActiveWaves(), wave).ConfigureAwait(false);
        }

        return map;
    }
}
