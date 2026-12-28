// <copyright file="GoblinBoxCraftingTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests the goblin combinations of the season 6 configuration, which create the Golden Box and the Silver Box.
/// The client sends the same mix id for both, so the server has to tell them apart by the items.
/// </summary>
[TestFixture]
public class GoblinBoxCraftingTest
{
    private const byte GoblinBoxMixId = 47;

    private GameConfiguration _gameConfiguration = null!;

    private IGameContext _gameContext = null!;

    /// <summary>
    /// Sets up the test environment by initializing the season 6 configuration data.
    /// </summary>
    [OneTimeSetUp]
    public async ValueTask SetupAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        await new DataInitialization(contextProvider, new NullLoggerFactory()).CreateInitialDataAsync(0, false).ConfigureAwait(false);
        this._gameConfiguration = (await contextProvider.CreateNewConfigurationContext().GetAsync<GameConfiguration>().ConfigureAwait(false)).First();

        var mapInitializer = new MapInitializer(this._gameConfiguration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var gameContext = new GameContext(this._gameConfiguration, contextProvider, mapInitializer, new NullLoggerFactory(), new PlugInManager(null, new NullLoggerFactory(), null, null), NullDropGenerator.Instance, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;
        this._gameContext = gameContext;
    }

    /// <summary>
    /// Tests that a key and its sealed box are combined into the opened box.
    /// </summary>
    /// <param name="keyNumber">The item number of the key.</param>
    /// <param name="sealedBoxNumber">The item number of the sealed box.</param>
    /// <param name="resultNumber">The item number of the opened box.</param>
    [TestCase(113, 121, 123)]
    [TestCase(112, 122, 124)]
    public async ValueTask KeyOpensItsSealedBoxAsync(short keyNumber, short sealedBoxNumber, short resultNumber)
    {
        var player = await this.CreatePlayerAtChaosGoblinAsync().ConfigureAwait(false);
        await this.AddToChaosMachineAsync(player, keyNumber).ConfigureAwait(false);
        await this.AddToChaosMachineAsync(player, sealedBoxNumber).ConfigureAwait(false);

        await new ItemCraftAction().MixItemsAsync(player, GoblinBoxMixId, 0).ConfigureAwait(false);

        var items = player.TemporaryStorage!.Items.ToList();
        Assert.That(items, Has.Count.EqualTo(1));
        Assert.That(items[0].Definition, Is.SameAs(this.GetItem(resultNumber)));
    }

    /// <summary>
    /// Tests that a key doesn't open the sealed box of the other key.
    /// </summary>
    [Test]
    public async ValueTask KeyDoesNotOpenOtherSealedBoxAsync()
    {
        var player = await this.CreatePlayerAtChaosGoblinAsync().ConfigureAwait(false);
        await this.AddToChaosMachineAsync(player, 112).ConfigureAwait(false); // Silver Key
        await this.AddToChaosMachineAsync(player, 121).ConfigureAwait(false); // Sealed Golden Box

        await new ItemCraftAction().MixItemsAsync(player, GoblinBoxMixId, 0).ConfigureAwait(false);

        Assert.That(player.TemporaryStorage!.Items.Select(item => item.Definition!.Number), Is.EquivalentTo(new short[] { 112, 121 }));
    }

    /// <summary>
    /// Tests that nothing is crafted when an ingredient or the result is deactivated, e.g. because it belongs
    /// to a later season than the server, and that the player keeps the items.
    /// </summary>
    /// <param name="deactivatedNumber">The item number of the deactivated item.</param>
    [TestCase(113)] // Gold Key, an ingredient
    [TestCase(123)] // Golden Box, the result
    public async ValueTask DeactivatedItemsAreNotCraftedAsync(short deactivatedNumber)
    {
        var deactivatedItem = this.GetItem(deactivatedNumber);
        deactivatedItem.IsActive = false;
        try
        {
            var player = await this.CreatePlayerAtChaosGoblinAsync().ConfigureAwait(false);
            await this.AddToChaosMachineAsync(player, 113).ConfigureAwait(false);
            await this.AddToChaosMachineAsync(player, 121).ConfigureAwait(false);

            await new ItemCraftAction().MixItemsAsync(player, GoblinBoxMixId, 0).ConfigureAwait(false);

            Assert.That(player.TemporaryStorage!.Items.Select(item => item.Definition!.Number), Is.EquivalentTo(new short[] { 113, 121 }));
        }
        finally
        {
            deactivatedItem.IsActive = true;
        }
    }

    /// <summary>
    /// Tests that a crafting with a random result never picks a deactivated one.
    /// </summary>
    [Test]
    public async ValueTask RandomResultIsNeverDeactivatedAsync()
    {
        const byte chaosWeaponMixId = 1;
        var chaosGoblin = this._gameConfiguration.Monsters.First(m => m.NpcWindow == NpcWindow.ChaosMachine);
        var settings = chaosGoblin.ItemCraftings.Single(c => c.Number == chaosWeaponMixId).SimpleCraftingSettings!;
        var results = settings.ResultItems.Select(r => r.ItemDefinition!).ToList();
        Assert.That(results, Has.Count.GreaterThan(1));
        foreach (var item in results.Skip(1))
        {
            item.IsActive = false;
        }

        try
        {
            var player = await this.CreatePlayerAtChaosGoblinAsync().ConfigureAwait(false);
            var handler = new TestableCraftingHandler(settings);
            for (var i = 0; i < 50; i++)
            {
                var created = await handler.CreateResultItemsAsync(player).ConfigureAwait(false);
                Assert.That(created.Single().Definition, Is.SameAs(results[0]));
                player.TemporaryStorage!.Clear();
            }
        }
        finally
        {
            results.ForEach(item => item.IsActive = true);
        }
    }

    private async ValueTask<Player> CreatePlayerAtChaosGoblinAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
        var chaosGoblin = this._gameConfiguration.Monsters.First(m => m.NpcWindow == NpcWindow.ChaosMachine);
        player.OpenedNpc = new NonPlayerCharacter(null!, chaosGoblin, null!);
        return player;
    }

    private async ValueTask AddToChaosMachineAsync(Player player, short number)
    {
        var item = player.PersistenceContext.CreateNew<Item>();
        item.Definition = this.GetItem(number);
        item.Durability = 1;
        Assert.That(await player.TemporaryStorage!.AddItemAsync(item).ConfigureAwait(false), Is.True);
    }

    private ItemDefinition GetItem(short number) => this._gameConfiguration.Items.Single(item => item.Group == 14 && item.Number == number);

    private class TestableCraftingHandler(SimpleCraftingSettings settings) : SimpleItemCraftingHandler(settings)
    {
        public ValueTask<List<Item>> CreateResultItemsAsync(Player player) => this.CreateOrModifyResultItemsAsync([], player, 0, 100);
    }
}
