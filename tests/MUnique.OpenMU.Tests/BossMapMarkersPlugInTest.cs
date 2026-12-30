// <copyright file="BossMapMarkersPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests for the <see cref="BossMapMarkersPlugIn"/>.
/// </summary>
[TestFixture]
public class BossMapMarkersPlugInTest
{
    private const short HydraNumber = 49;

    private static readonly TimeSpan RespawnDelay = TimeSpan.FromMinutes(70);

    private readonly List<GameServerContext> _gameContexts = new();

    /// <summary>
    /// Disposes the created game contexts.
    /// </summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        foreach (var gameContext in this._gameContexts)
        {
            await gameContext.DisposeAsync().ConfigureAwait(false);
        }

        this._gameContexts.Clear();
    }

    /// <summary>
    /// Tests that a boss name is cut to the 20 bytes (UTF-8) of the name field of a marker, without splitting a character.
    /// </summary>
    /// <param name="name">The name of the boss.</param>
    /// <param name="expected">The expected name in the marker.</param>
    [TestCase("Hydra", "Hydra")]
    [TestCase("Death Spirit (Trainee Soldier)", "Death Spirit (Traine")]
    [TestCase("ÄÄÄÄÄÄÄÄÄÄÄÄ", "ÄÄÄÄÄÄÄÄÄÄ")]
    [TestCase("abcdefghijklmnopqrs😀", "abcdefghijklmnopqrs")]
    public void BossNameIsCutToTheNameField(string name, string expected)
    {
        var result = MUnique.OpenMU.GameServer.RemoteView.World.ShowBossMapMarkersExtendedPlugIn.FitName(name);

        Assert.That(result, Is.EqualTo(expected));
        Assert.That(Encoding.UTF8.GetByteCount(result), Is.LessThanOrEqualTo(MUnique.OpenMU.GameServer.RemoteView.World.ShowBossMapMarkersExtendedPlugIn.NameLength));
    }

    /// <summary>
    /// An alive boss is shown at its position.
    /// </summary>
    [Test]
    public async Task AliveBossIsShownAtItsPositionAsync()
    {
        var (plugIn, monster, _) = await this.CreateSetupAsync(HydraNumber).ConfigureAwait(false);

        var marker = plugIn.GetMarkers(monster.CurrentMap).Single();

        Assert.That(marker.Name, Is.EqualTo("Hydra"));
        Assert.That(marker.IsAlive, Is.True);
        Assert.That(marker.Position, Is.EqualTo(new Point(100, 110)));
    }

    /// <summary>
    /// A killed boss is shown at the place of its death, with the remaining time until its respawn.
    /// </summary>
    [Test]
    public async Task KilledBossIsShownWithItsRespawnTimeAsync()
    {
        var (plugIn, monster, killer) = await this.CreateSetupAsync(HydraNumber).ConfigureAwait(false);

        await monster.ApplyPoisonDamageAsync(killer, 10).ConfigureAwait(false);
        Assert.That(monster.IsAlive, Is.False);
        await plugIn.AttackableGotKilledAsync(monster, killer).ConfigureAwait(false);

        var marker = plugIn.GetMarkers(monster.CurrentMap).Single();
        Assert.That(marker.IsAlive, Is.False);
        Assert.That(marker.Position, Is.EqualTo(new Point(100, 110)));
        Assert.That(marker.RespawnIn, Is.GreaterThan(RespawnDelay - TimeSpan.FromMinutes(1)).And.LessThanOrEqualTo(RespawnDelay));
    }

    /// <summary>
    /// Monsters which aren't configured as bosses aren't shown.
    /// </summary>
    [Test]
    public async Task OtherMonstersAreNotShownAsync()
    {
        var (plugIn, monster, killer) = await this.CreateSetupAsync(1).ConfigureAwait(false);

        Assert.That(plugIn.GetMarkers(monster.CurrentMap), Is.Empty);

        await monster.ApplyPoisonDamageAsync(killer, 10).ConfigureAwait(false);
        await plugIn.AttackableGotKilledAsync(monster, killer).ConfigureAwait(false);
        Assert.That(plugIn.GetMarkers(monster.CurrentMap), Is.Empty);
    }

    /// <summary>
    /// The boss status shows an alive boss as alive, and a killed boss with the remaining time until its respawn.
    /// </summary>
    [Test]
    public async Task BossStatusShowsAliveAndKilledBossAsync()
    {
        var (plugIn, monster, killer) = await this.CreateSetupAsync(HydraNumber).ConfigureAwait(false);
        monster.CurrentMap.Definition.MonsterSpawns.Add(monster.SpawnArea);
        monster.CurrentMap.Definition.Name = "Lorencia";

        var alive = (await plugIn.GetBossStatusesAsync(killer.GameContext).ConfigureAwait(false)).Single();
        Assert.That(alive, Is.EqualTo(new BossStatus("Hydra", "Lorencia", true, TimeSpan.Zero)));

        await monster.ApplyPoisonDamageAsync(killer, 10).ConfigureAwait(false);
        await plugIn.AttackableGotKilledAsync(monster, killer).ConfigureAwait(false);

        var killed = (await plugIn.GetBossStatusesAsync(killer.GameContext).ConfigureAwait(false)).Single();
        Assert.That(killed.IsAlive, Is.False);
        Assert.That(killed.RespawnIn, Is.GreaterThan(RespawnDelay - TimeSpan.FromMinutes(1)).And.LessThanOrEqualTo(RespawnDelay));
    }

    /// <summary>Checks the timer can publish an actual kill from the map markers.</summary>
    [Test]
    public async Task PublishKilledBossAsync()
    {
        var (markers, monster, killer) = await this.CreateSetupAsync(HydraNumber).ConfigureAwait(false);
        monster.CurrentMap.Definition.MonsterSpawns.Add(monster.SpawnArea);
        monster.CurrentMap.Definition.Name = "Atlans";
        await monster.ApplyPoisonDamageAsync(killer, 10).ConfigureAwait(false);
        await markers.AttackableGotKilledAsync(monster, killer).ConfigureAwait(false);
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var publisher = new BossStatusPublisher(directory.FullName);
            await publisher.PublishAsync((IGameServerContext)killer.GameContext, markers).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(directory.FullName, "bosses-1.json")).ConfigureAwait(false));
            var boss = doc.RootElement.GetProperty("bosses")[0];
            Assert.That(boss.GetProperty("name").GetString(), Is.EqualTo("Hydra"));
            Assert.That(boss.GetProperty("map").GetString(), Is.EqualTo("Atlans"));
            Assert.That(boss.GetProperty("alive").GetBoolean(), Is.False);
            Assert.That(boss.GetProperty("respawn").GetInt64(), Is.GreaterThan(doc.RootElement.GetProperty("updated").GetInt64()));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Checks that channels publish independently and a respawn clears the deadline.</summary>
    [Test]
    public async Task PublishBossStatusAsync()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var dead = new BossStatus("Hydra", "Atlans", false, TimeSpan.FromMinutes(5));
            var alive = dead with { IsAlive = true, RespawnIn = TimeSpan.Zero };
            await BossStatusPublisher.WriteAsync(directory.FullName, 0, [dead]).ConfigureAwait(false);
            await BossStatusPublisher.WriteAsync(directory.FullName, 1, [dead]).ConfigureAwait(false);
            await BossStatusPublisher.WriteAsync(directory.FullName, 0, [alive]).ConfigureAwait(false);
            foreach (var file in directory.GetFiles("*.json"))
            {
                using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(file.FullName).ConfigureAwait(false));
                var channel = doc.RootElement.GetProperty("channel").GetInt32();
                var boss = doc.RootElement.GetProperty("bosses")[0];
                Assert.That(file.Name, Is.EqualTo($"bosses-{channel}.json"));
                Assert.That(boss.GetProperty("alive").GetBoolean(), Is.EqualTo(channel == 0));
                if (channel == 0)
                {
                    Assert.That(boss.GetProperty("respawn").ValueKind, Is.EqualTo(JsonValueKind.Null));
                }
                else
                {
                    Assert.That(boss.GetProperty("respawn").GetInt64() - doc.RootElement.GetProperty("updated").GetInt64(), Is.EqualTo(300000));
                }
            }

            Assert.That(directory.GetFiles(), Has.Length.EqualTo(2));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>
    /// The bosses of a map which wasn't created yet are alive, because they spawn when the map gets created.
    /// </summary>
    [Test]
    public async Task BossOfNotCreatedMapIsAliveAsync()
    {
        var (plugIn, monster, killer) = await this.CreateSetupAsync(HydraNumber).ConfigureAwait(false);
        var otherMap = new BasicModel.GameMapDefinition { Number = 200, Name = "Atlans" };
        otherMap.MonsterSpawns.Add(new BasicModel.MonsterSpawnArea
        {
            MonsterDefinition = monster.Definition,
            GameMap = otherMap,
            Quantity = 1,
            SpawnTrigger = SpawnTrigger.Automatic,
        });
        killer.GameContext.Configuration.Maps.Add(otherMap);

        var status = (await plugIn.GetBossStatusesAsync(killer.GameContext).ConfigureAwait(false)).Single();

        Assert.That(status, Is.EqualTo(new BossStatus("Hydra", "Atlans", true, TimeSpan.Zero)));
    }

    /// <summary>
    /// The bosses of an inactive map aren't listed, because the map can't be created and they never spawn.
    /// </summary>
    [Test]
    public async Task BossOfInactiveMapIsNotListedAsync()
    {
        var (plugIn, monster, killer) = await this.CreateSetupAsync(HydraNumber).ConfigureAwait(false);
        var inactiveMap = new BasicModel.GameMapDefinition { Number = 34, Name = "Crywolf Fortress", IsActive = false };
        inactiveMap.MonsterSpawns.Add(new BasicModel.MonsterSpawnArea
        {
            MonsterDefinition = monster.Definition,
            GameMap = inactiveMap,
            Quantity = 1,
            SpawnTrigger = SpawnTrigger.Automatic,
        });
        killer.GameContext.Configuration.Maps.Add(inactiveMap);

        var statuses = await plugIn.GetBossStatusesAsync(killer.GameContext).ConfigureAwait(false);

        Assert.That(statuses, Is.Empty);
    }

    /// <summary>
    /// Helper damage is blocked for bosses and allowed again when the helper stops.
    /// </summary>
    [TestCase(HydraNumber, true)]
    [TestCase((short)1, false)]
    public async Task HelperDamageRespectsBossListAsync(short number, bool isBoss)
    {
        var (_, monster, player) = await this.CreateSetupAsync(number).ConfigureAwait(false);
        var active = new ConstantElement(1);
        player.Attributes!.AddElement(active, Stats.IsMuHelperActive);
        if (isBoss)
        {
            Assert.That(await monster.AttackByAsync(player, null, false).ConfigureAwait(false), Is.Null);
        }

        await monster.ApplyPoisonDamageAsync(player, 10).ConfigureAwait(false);
        Assert.That(monster.IsAlive, Is.EqualTo(isBoss));
        if (isBoss)
        {
            player.Attributes.RemoveElement(active, Stats.IsMuHelperActive);
            await monster.ApplyPoisonDamageAsync(player, 10).ConfigureAwait(false);
            Assert.That(monster.IsAlive, Is.False);
        }
    }

    private async ValueTask<(BossMapMarkersPlugIn PlugIn, Monster Monster, Player Killer)> CreateSetupAsync(short monsterNumber)
    {
        var gameContext = this.CreateGameServerContext();
        var killer = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        var map = await gameContext.GetMapAsync(0).ConfigureAwait(false);

        // A unique id, because the attributes of monster definitions are cached by their id.
        var monsterDefinition = new BasicModel.MonsterDefinition
        {
            Id = Guid.NewGuid(),
            Number = monsterNumber,
            Designation = "Hydra",
            RespawnDelay = RespawnDelay,
        };
        var spawnArea = new MonsterSpawnArea
        {
            MonsterDefinition = monsterDefinition,
            GameMap = map!.Definition,
            X1 = 100,
            Y1 = 110,
            X2 = 100,
            Y2 = 110,
            Quantity = 1,
            SpawnTrigger = SpawnTrigger.Automatic,
            MaximumHealthOverride = 1,
        };
        var monster = new Monster(
            spawnArea,
            monsterDefinition,
            map,
            NullDropGenerator.Instance,
            new Mock<INpcIntelligence>().Object,
            gameContext.PlugInManager,
            gameContext.PathFinderPool);
        monster.Initialize();
        await map.AddAsync(monster).ConfigureAwait(false);
        return (new BossMapMarkersPlugIn(), monster, killer);
    }

    private GameServerContext CreateGameServerContext()
    {
        var gameConfiguration = PlayerTestHelper.CreateGameConfiguration();
        var plugInManager = GameContextTestHelper.CreatePlugInManager();
        var mapInitializer = new MapInitializer(gameConfiguration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var gameServerContext = new GameServerContext(
            new BasicModel.GameServerDefinition
            {
                ServerID = 1,
                GameConfiguration = gameConfiguration,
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
        mapInitializer.PlugInManager = gameServerContext.PlugInManager;
        mapInitializer.PathFinderPool = gameServerContext.PathFinderPool;

        // Nothing should run in the background, which could affect other tests.
        gameServerContext.StopPeriodicTasks();
        this._gameContexts.Add(gameServerContext);
        return gameServerContext;
    }
}
