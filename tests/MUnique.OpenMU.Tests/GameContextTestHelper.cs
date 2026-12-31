// <copyright file="GameContextTestHelper.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.FarmReturn;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.GameLogic.TradeLog;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Helper functions to create test game contexts.
/// </summary>
public static class GameContextTestHelper
{
    /// <summary>
    /// Creates a game context.
    /// </summary>
    /// <param name="additionalPlugInConfigurations">Additional plugin configurations which should be applied, e.g. to deactivate specific plugins.</param>
    /// <param name="dropGenerator">The drop generator to use, e.g. to test reward item drops. Defaults to <see cref="NullDropGenerator"/>, which never generates anything.</param>
    /// <param name="maximumLevel">The maximum character level of the configuration. Needs to be greater than 0 for tests which grant experience, since experience gain stops at the maximum level.</param>
    /// <param name="contextProvider">The persistence context provider, e.g. to let saves fail. By default, it's all in memory.</param>
    /// <returns>The game context with MuHelperFeaturePlugIn configured.</returns>
    public static IGameContext CreateGameContext(IEnumerable<PlugInConfiguration>? additionalPlugInConfigurations = null, IDropGenerator? dropGenerator = null, short maximumLevel = 0, IPersistenceContextProvider? contextProvider = null)
    {
        dropGenerator ??= NullDropGenerator.Instance;
        contextProvider ??= new InMemoryPersistenceContextProvider();
        var context = contextProvider.CreateNewContext();
        var gameConfig = context.CreateNew<MUnique.OpenMU.Persistence.BasicModel.GameConfiguration>();
        var mapDef = context.CreateNew<MUnique.OpenMU.Persistence.BasicModel.GameMapDefinition>();
        mapDef.Number = 0;
        mapDef.TerrainData = new byte[ushort.MaxValue + 3];
        gameConfig.Maps.Add(mapDef);
        gameConfig.MaximumPartySize = 5;
        gameConfig.RecoveryInterval = int.MaxValue;
        gameConfig.MaximumInventoryMoney = int.MaxValue;
        gameConfig.ItemDropDuration = TimeSpan.FromMinutes(1);
        gameConfig.MaximumLevel = maximumLevel;

        var mapInitializer = new MapInitializer(gameConfig, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var plugInConfigurations = new List<PlugInConfiguration>
        {
            new ()
            {
                TypeId = new Guid("E90A72C3-0459-4323-B6D3-171F88D35542"), // MuHelperFeaturePlugIn
                IsActive = true,
            },

            // It's disabled by default, and would change the inventory size of the test characters.
            new ()
            {
                TypeId = typeof(StartingInventoryExtensionsPlugIn).GUID,
                IsActive = false,
            },
        };

        if (additionalPlugInConfigurations is { })
        {
            plugInConfigurations.AddRange(additionalPlugInConfigurations);
        }

        var plugInManager = CreatePlugInManager([.. plugInConfigurations]);
        var gameContext = new GameContext(gameConfig, contextProvider, mapInitializer, new NullLoggerFactory(), plugInManager, dropGenerator, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;

        return gameContext;
    }

    /// <summary>
    /// Creates a plugin manager with all plugins for a game context of a test.
    /// </summary>
    /// <remarks>
    /// The <see cref="OlympiadPlugIn"/> is disabled by default. If it was active, the periodic tasks of all game contexts
    /// of the tests, which run in parallel, would write the same files. For the same reason, the
    /// <see cref="BossMapMarkersPlugIn"/> doesn't save the respawn times of killed bosses, and there's no trade log
    /// and neither an <see cref="OfflineStorePlugIn"/> nor a <see cref="FarmReturnPlugIn"/>.
    /// </remarks>
    /// <param name="plugInConfigurations">The plugin configurations which should be applied, e.g. to deactivate specific plugins.</param>
    /// <returns>The plugin manager.</returns>
    internal static PlugInManager CreatePlugInManager(params PlugInConfiguration[] plugInConfigurations)
    {
        var olympiad = new PlugInConfiguration { TypeId = typeof(OlympiadPlugIn).GUID, IsActive = false };
        var bosses = new PlugInConfiguration
        {
            TypeId = typeof(BossMapMarkersPlugIn).GUID,
            IsActive = true,
            CustomConfiguration = $$"""{"{{nameof(BossMapMarkersConfiguration.RespawnTimesDirectoryPath)}}":""}""",
        };
        var tradeLog = new PlugInConfiguration { TypeId = typeof(TradeLogPlugIn).GUID, IsActive = false };
        var offlineStore = new PlugInConfiguration { TypeId = typeof(OfflineStorePlugIn).GUID, IsActive = false };
        var farmReturn = new PlugInConfiguration { TypeId = typeof(FarmReturnPlugIn).GUID, IsActive = false };
        return new PlugInManager([olympiad, bosses, tradeLog, offlineStore, farmReturn, .. plugInConfigurations], new NullLoggerFactory(), null, null);
    }
}
