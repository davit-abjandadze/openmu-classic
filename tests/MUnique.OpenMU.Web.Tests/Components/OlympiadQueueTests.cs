// <copyright file="OlympiadQueueTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Components;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;
using MUnique.OpenMU.Web.AdminPanel.Components;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests the display of the Olympiad queue in the control center.
/// </summary>
[TestFixture]
public class OlympiadQueueTests
{
    /// <summary>
    /// The number of waiting characters is shown, and a stopped host is reported instead of an empty queue.
    /// </summary>
    /// <param name="state">The state of the server which hosts the Olympiad.</param>
    /// <param name="expected">The expected text.</param>
    [TestCase(ServerState.Started, "Waiting for an opponent: 0")]
    [TestCase(ServerState.Stopped, "Start the Olympiad host")]
    public void ShowsQueueOrReason(ServerState state, string expected)
    {
        var manager = new PlugInManager([new PlugInConfiguration { TypeId = typeof(OlympiadPlugIn).GUID, IsActive = true }], NullLoggerFactory.Instance, null, null);
        var game = new Mock<IGameServerContext>();
        game.SetupGet(g => g.PlugInManager).Returns(manager);
        var server = new Mock<IGameServer>();
        server.SetupGet(s => s.ServerState).Returns(state);
        server.As<IGameServerContextProvider>().SetupGet(s => s.Context).Returns(game.Object);
        var servers = new Mock<IServerProvider>();
        servers.SetupGet(s => s.Servers).Returns([server.Object]);

        using var context = new BunitContext();
        context.Services.AddSingleton(new LiveGameOperations(
            servers.Object,
            Mock.Of<IPersistenceContextProvider>(),
            Mock.Of<IDataSource<GameConfiguration>>(),
            Mock.Of<ILoginServer>(),
            AdminOperationTestServices.CreateExecutor(),
            new AdminChangeConfirmation(TimeProvider.System),
            new AdminWriteSettings()));

        var component = context.Render<OlympiadQueue>();

        component.WaitForAssertion(() => Assert.That(component.Markup, Does.Contain(expected)));
    }
}
