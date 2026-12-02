// <copyright file="OfflineAccountServiceTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.OnlineAccounts;

using Moq;
using MUnique.OpenMU.Interfaces;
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
}
