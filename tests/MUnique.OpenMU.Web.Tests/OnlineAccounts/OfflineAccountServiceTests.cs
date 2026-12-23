// <copyright file="OfflineAccountServiceTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.OnlineAccounts;

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.PlugIns;
using MUnique.OpenMU.Web.Shared.Services;

/// <summary>
/// Tests for the <see cref="OfflineAccountService"/>.
/// </summary>
[TestFixture]
public class OfflineAccountServiceTests
{
    /// <summary>
    /// Stopping an offline session reaches the game server with the session's id, even when another
    /// server with the same id, like the chat server, is listed before it.
    /// </summary>
    /// <param name="prependNonGameServer">Whether a non-game server with the same id is listed first.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async Task StopOfflinePlayer_DisconnectsMatchingGameServerAsync(bool prependNonGameServer)
    {
        const string AccountName = "test-user";
        const byte ServerId = 0;
        var gameServer = new Mock<IGameServer>(MockBehavior.Strict);
        gameServer.SetupGet(s => s.Id).Returns(ServerId);
        gameServer.Setup(s => s.DisconnectAccountAsync(AccountName)).Returns(new ValueTask<bool>(true));
        var otherGameServer = new Mock<IGameServer>(MockBehavior.Strict);
        otherGameServer.SetupGet(s => s.Id).Returns(ServerId + 1);
        var servers = new List<IManageableServer> { otherGameServer.Object, gameServer.Object };
        if (prependNonGameServer)
        {
            var nonGameServer = new Mock<IManageableServer>(MockBehavior.Strict);
            nonGameServer.SetupGet(s => s.Id).Returns(ServerId);
            nonGameServer.SetupGet(s => s.Type).Returns(ServerType.ChatServer);
            servers.Insert(0, nonGameServer.Object);
        }

        var provider = new Mock<IServerProvider>();
        provider.SetupGet(p => p.Servers).Returns(servers);
        var service = new OfflineAccountService(provider.Object);

        await service.StopOfflinePlayerAsync(new OfflineAccount(AccountName, ServerId, DateTime.UtcNow)).ConfigureAwait(false);

        gameServer.Verify(s => s.DisconnectAccountAsync(AccountName), Times.Once);
        otherGameServer.Verify(s => s.DisconnectAccountAsync(It.IsAny<string>()), Times.Never);
    }

    /// <summary>
    /// The offline sessions are shown when players can start any kind of them.
    /// </summary>
    /// <param name="isOfflevelActive">If set to <c>true</c>, the plugin of <c>/offlevel</c> is active.</param>
    /// <param name="isOfflineStoreActive">If set to <c>true</c>, the plugin of the offline store is active.</param>
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public void OfflineSessions_AreShownWithAnyActivePlugIn(bool isOfflevelActive, bool isOfflineStoreActive)
    {
        var plugInManager = new PlugInManager(null, NullLoggerFactory.Instance, null, null);
        plugInManager.RegisterPlugIn<IChatCommandPlugIn, OfflineLevelingChatCommandPlugIn>();
        plugInManager.RegisterPlugIn<IChatCommandPlugIn, OfflineStorePlugIn>();
        if (!isOfflevelActive)
        {
            plugInManager.DeactivatePlugIn<OfflineLevelingChatCommandPlugIn>();
        }

        if (!isOfflineStoreActive)
        {
            plugInManager.DeactivatePlugIn<OfflineStorePlugIn>();
        }

        var context = new Mock<IGameServerContext>();
        context.SetupGet(c => c.PlugInManager).Returns(plugInManager);
        var server = new Mock<IManageableServer>();
        server.As<IGameServerContextProvider>().SetupGet(s => s.Context).Returns(context.Object);
        var provider = new Mock<IServerProvider>();
        provider.SetupGet(p => p.Servers).Returns([server.Object]);

        Assert.That(new OfflineAccountService(provider.Object).IsOfflevelFeatureAvailable(), Is.EqualTo(isOfflevelActive || isOfflineStoreActive));
    }
}
