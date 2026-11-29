// <copyright file="BossAndBoxAnnouncementsPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests for the <see cref="BossAndBoxAnnouncementsPlugIn"/>.
/// </summary>
[TestFixture]
public class BossAndBoxAnnouncementsPlugInTest
{
    private const short DarkPhoenixNumber = 77;

    private static readonly TimeSpan RespawnDelay = TimeSpan.FromMinutes(240);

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
    /// The kill of a boss is announced with the names of the killer and the boss.
    /// </summary>
    [Test]
    public async Task BossKillIsAnnouncedAsync()
    {
        var (plugIn, monster, killer) = await this.CreateSetupAsync(DarkPhoenixNumber).ConfigureAwait(false);

        await plugIn.AttackableGotKilledAsync(monster, killer).ConfigureAwait(false);

        Mock.Get(killer.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!).Verify(v => v!.ShowMessageAsync("Negroid killed Dark Phoenix!", MessageType.GoldenCenter), Times.Once);
    }

    /// <summary>
    /// The kill of a monster which isn't a boss isn't announced.
    /// </summary>
    [Test]
    public async Task OtherMonsterKillIsNotAnnouncedAsync()
    {
        var (plugIn, monster, killer) = await this.CreateSetupAsync(1).ConfigureAwait(false);

        await plugIn.AttackableGotKilledAsync(monster, killer).ConfigureAwait(false);

        Mock.Get(killer.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!).Verify(v => v!.ShowMessageAsync(It.IsAny<string>(), It.IsAny<MessageType>()), Times.Never);
    }

    /// <summary>
    /// The opening of a Box of Kundun +5 is announced with the dropped item and its level.
    /// A Box of Kundun +3 isn't announced.
    /// </summary>
    /// <param name="boxLevel">The level of the Box of Luck.</param>
    /// <param name="expectedBoxName">The expected name of the box in the announcement, or <see langword="null"/> if it isn't announced.</param>
    [TestCase((byte)12, "Kundun +5")]
    [TestCase((byte)11, "Kundun +4")]
    [TestCase((byte)10, null)]
    public async Task BoxOpeningIsAnnouncedAsync(byte boxLevel, string? expectedBoxName)
    {
        var (plugIn, _, player) = await this.CreateSetupAsync(1).ConfigureAwait(false);
        var box = new BasicModel.Item { Definition = new BasicModel.ItemDefinition { Group = 14, Number = 11, Name = "Box of Luck" }, Level = boxLevel };
        var droppedItem = new BasicModel.Item { Definition = new BasicModel.ItemDefinition { Group = 8, Number = 1, Name = "Great Dragon Pants" }, Level = 9 };

        await plugIn.ItemBoxOpenedAsync(player, box, droppedItem).ConfigureAwait(false);

        var messageView = Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!);
        if (expectedBoxName is null)
        {
            messageView.Verify(v => v!.ShowMessageAsync(It.IsAny<string>(), It.IsAny<MessageType>()), Times.Never);
        }
        else
        {
            messageView.Verify(v => v!.ShowMessageAsync($"Negroid opened {expectedBoxName}: Great Dragon Pants +9", MessageType.GoldenCenter), Times.Once);
        }
    }

    private async ValueTask<(BossAndBoxAnnouncementsPlugIn PlugIn, Monster Monster, Player Killer)> CreateSetupAsync(short monsterNumber)
    {
        var gameContext = this.CreateGameServerContext();
        var killer = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        killer.SelectedCharacter!.Name = "Negroid";
        await gameContext.AddPlayerAsync(killer).ConfigureAwait(false);
        var map = await gameContext.GetMapAsync(0).ConfigureAwait(false);

        // A unique id, because the attributes of monster definitions are cached by their id.
        var monsterDefinition = new BasicModel.MonsterDefinition
        {
            Id = Guid.NewGuid(),
            Number = monsterNumber,
            Designation = "Dark Phoenix",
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
        return (new BossAndBoxAnnouncementsPlugIn(), monster, killer);
    }

    private GameServerContext CreateGameServerContext()
    {
        var gameConfiguration = PlayerTestHelper.CreateGameConfiguration();
        var plugInManager = new PlugInManager([], NullLoggerFactory.Instance, null, null);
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
