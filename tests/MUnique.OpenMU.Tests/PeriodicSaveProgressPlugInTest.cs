// <copyright file="PeriodicSaveProgressPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests for the <see cref="PeriodicSaveProgressPlugIn"/>.
/// </summary>
[TestFixture]
public class PeriodicSaveProgressPlugInTest
{
    /// <summary>
    /// The game servers of a process share the plugin, but each one saves its players in the configured interval.
    /// </summary>
    [Test]
    public async Task EveryServerSavesInEachIntervalAsync()
    {
        var (server0, playerContext0) = await CreateServerWithPlayerAsync().ConfigureAwait(false);
        await using var disposableServer0 = server0.ConfigureAwait(false);
        var (server1, playerContext1) = await CreateServerWithPlayerAsync().ConfigureAwait(false);
        await using var disposableServer1 = server1.ConfigureAwait(false);
        var plugIn = new PeriodicSaveProgressPlugIn { Configuration = new PeriodicSaveProgressPlugInConfiguration { Interval = TimeSpan.FromHours(1) } };

        async Task RunAndVerifyAsync(int expectedSaves)
        {
            await plugIn.ExecuteTaskAsync(server0).ConfigureAwait(false);
            await plugIn.ExecuteTaskAsync(server1).ConfigureAwait(false);
            playerContext0.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Exactly(expectedSaves));
            playerContext1.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Exactly(expectedSaves));
        }

        await RunAndVerifyAsync(1).ConfigureAwait(false);
        await RunAndVerifyAsync(1).ConfigureAwait(false);

        plugIn.ForceStart();
        await RunAndVerifyAsync(2).ConfigureAwait(false);
    }

    private static async Task<(GameContext Server, Mock<IPlayerContext> PlayerContext)> CreateServerWithPlayerAsync()
    {
        var playerContext = new Mock<IPlayerContext>();
        playerContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).Returns(new ValueTask<bool>(true));
        var provider = new Mock<IPersistenceContextProvider>();
        provider.Setup(p => p.CreateNewPlayerContext(It.IsAny<GameConfiguration>())).Returns(playerContext.Object);
        var configuration = PlayerTestHelper.CreateGameConfiguration();
        var mapInitializer = new MapInitializer(configuration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var server = new GameContext(configuration, provider.Object, mapInitializer, new NullLoggerFactory(), new PlugInManager(null, new NullLoggerFactory(), null, null), NullDropGenerator.Instance, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = server.PlugInManager;
        mapInitializer.PathFinderPool = server.PathFinderPool;

        var player = await PlayerTestHelper.CreatePlayerAsync(server).ConfigureAwait(false);
        await server.AddPlayerAsync(player).ConfigureAwait(false);
        playerContext.Invocations.Clear();
        return (server, playerContext);
    }
}
