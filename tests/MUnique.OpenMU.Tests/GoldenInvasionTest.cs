// <copyright file="GoldenInvasionTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence.Initialization.Updates;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Runs the Golden Invasion of the classic data: the Golden Lizard Kings and Golden Tantallos are as strong as the Death Beam Knight,
/// and each kill of one announces how many of them are left.
/// </summary>
[TestFixture]
public class GoldenInvasionTest
{
    private const short LizardKingNumber = 80;
    private const short TantallosNumber = 82;
    private const short GoldenWheelNumber = 83;

    private GameContext _gameContext = null!;
    private GoldenInvasionPlugIn _invasion = null!;
    private GameMap _atlans = null!;
    private GameMap _tarkan = null!;

    /// <summary>Creates the classic data, a game context and the invasion with its configuration.</summary>
    [OneTimeSetUp]
    public async Task CreateGameAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        await new ClassicDataInitialization(contextProvider, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);
        using var context = contextProvider.CreateNewContext();
        var configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).Single();

        var mapInitializer = new MapInitializer(configuration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var plugInManager = new PlugInManager(configuration.PlugInConfigurations, NullLoggerFactory.Instance, null, null);
        plugInManager.DeactivatePlugIn<OlympiadPlugIn>(); // Its files are shared by all game contexts of the process.
        this._gameContext = new GameContext(configuration, contextProvider, mapInitializer, NullLoggerFactory.Instance, plugInManager, NullDropGenerator.Instance, new ConfigurationChangeMediator());
        this._gameContext.StopPeriodicTasks();
        mapInitializer.PlugInManager = this._gameContext.PlugInManager;
        mapInitializer.PathFinderPool = this._gameContext.PathFinderPool;
        this._atlans = (await this._gameContext.GetMapAsync(7).ConfigureAwait(false))!;
        this._tarkan = (await this._gameContext.GetMapAsync(8).ConfigureAwait(false))!;

        this._gameContext.FeaturePlugIns.GetPlugIn<BossResetDamagePlugIn>()!.Configuration = configuration.PlugInConfigurations.Single(c => c.TypeId == typeof(BossResetDamagePlugIn).GUID)
            .GetConfiguration<BossResetDamageConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        var invasionConfiguration = configuration.PlugInConfigurations.Single(c => c.TypeId == typeof(GoldenInvasionPlugIn).GUID)
            .GetConfiguration<PeriodicInvasionConfiguration>(new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler())!;
        invasionConfiguration.PreStartMessageDelay = TimeSpan.Zero;
        this._invasion = new GoldenInvasionPlugIn { Configuration = invasionConfiguration };
    }

    /// <summary>Stops the timers.</summary>
    [OneTimeTearDown]
    public async Task DisposeAsync() => await this._gameContext.DisposeAsync().ConfigureAwait(false);

    /// <summary>
    /// Four of each golden monster with the Box of Kundun +4 appear, as strong as the Death Beam Knight and with the damage rules of the bosses.
    /// Each kill of one is announced with the numbers of the remaining ones, but not the kill of another golden monster.
    /// </summary>
    [Test]
    public async Task KillsAnnounceTheRemainingGoldensAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
        player.SelectedCharacter!.Name = "Negroid";
        player.Attributes!.AddElement(new ConstantElement(100_000), Stats.AttackRatePvm);
        player.Attributes.AddElement(new ConstantElement(5_000), Stats.MinimumPhysBaseDmg);
        player.Attributes.AddElement(new ConstantElement(5_000), Stats.MaximumPhysBaseDmg);
        await this._gameContext.AddPlayerAsync(player).ConfigureAwait(false);
        var messages = new List<string>();
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Setup(v => v!.ShowMessageAsync(It.IsAny<string>(), MessageType.GoldenCenter))
            .Callback<string, MessageType>((message, _) => messages.Add(message));

        this._invasion.ForceStart();
        await this._invasion.ExecuteTaskAsync(this._gameContext).ConfigureAwait(false);
        await this._invasion.ExecuteTaskAsync(this._gameContext).ConfigureAwait(false);

        var lizards = GetMonsters(this._atlans, LizardKingNumber);
        var tantallos = GetMonsters(this._tarkan, TantallosNumber);
        Assert.That(lizards, Has.Count.EqualTo(4));
        Assert.That(tantallos, Has.Count.EqualTo(4));
        foreach (var monster in lizards.Concat(tantallos))
        {
            Assert.That(monster.Health, Is.EqualTo(2_000_000));
            Assert.That(monster.Attributes[Stats.MinimumPhysBaseDmg], Is.EqualTo(1_900));
            Assert.That(monster.Attributes[Stats.MaximumPhysBaseDmg], Is.EqualTo(2_200));
            Assert.That(monster.Attributes[Stats.DefenseBase], Is.EqualTo(850));
            Assert.That(BossResetDamagePlugIn.IsActiveBoss(player, monster), Is.True);
            Assert.That(BossResetDamagePlugIn.GetDamage(player, monster, 50_000), Is.EqualTo(ClassicBosses.MaxDamage));
        }

        messages.Clear();
        await KillAsync(GetMonsters(this._tarkan, GoldenWheelNumber)[0], player).ConfigureAwait(false);
        await Task.Delay(200).ConfigureAwait(false);
        Assert.That(messages, Is.Empty);

        var expected = new List<string>();
        for (var left = 3; left >= 0; left--)
        {
            await KillAsync(tantallos[left], player).ConfigureAwait(false);
            expected.Add($"Negroid killed Golden Tantallos! Left: Golden Lizard King 4, Golden Tantallos {left}");
            Assert.That(() => messages, Is.EqualTo(expected).After(5_000, 20));
        }

        for (var left = 3; left >= 0; left--)
        {
            await KillAsync(lizards[left], player).ConfigureAwait(false);
            expected.Add(left > 0 ? $"Negroid killed Golden Lizard King! Left: Golden Lizard King {left}, Golden Tantallos 0" : "Negroid killed the last Golden Lizard King! None are left.");
            Assert.That(() => messages, Is.EqualTo(expected).After(5_000, 20));
        }
    }

    /// <summary>
    /// The golden monsters never appear on the outermost tiles of the map, which are walkable in Devias and Tarkan, but behind the walls.
    /// </summary>
    [Test]
    public void GoldensDontAppearBehindTheWalls()
    {
        Assert.That(this._tarkan.Terrain.WalkMap[1, 255], Is.True, "precondition: the outermost tiles are walkable");
        for (var i = 0; i < 20_000; i++)
        {
            var point = this._tarkan.Terrain.RandomWalkableCoordinate!.Value;
            Assert.That(point.X is > 0 and < 255 && point.Y is > 0 and < 255, Is.True, point.ToString());
        }
    }

    private static List<Monster> GetMonsters(GameMap map, short number)
        => map.GetAttackablesInRange(new Pathfinding.Point(128, 128), 255).OfType<Monster>().Where(m => m.Definition.Number == number && m.IsAlive).ToList();

    private static async Task KillAsync(Monster monster, Player player)
    {
        monster.Health = 1;
        player.SetCurrentMapSilently(monster.CurrentMap);
        player.Position = monster.Position;
        for (var i = 0; i < 200 && monster.IsAlive; i++)
        {
            // A hit can miss.
            await monster.AttackByAsync(player, null, false).ConfigureAwait(false);
        }

        Assert.That(monster.IsAlive, Is.False);
    }
}
