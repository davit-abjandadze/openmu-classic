// <copyright file="PartyPositionsRemoteViewTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.GameServer.RemoteView.Party;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests the message with the positions of the party members to the open source client.
/// </summary>
[TestFixture]
public class PartyPositionsRemoteViewTest
{
    private static readonly ClientVersion OpenSourceClient = new(106, 3, ClientLanguage.English);

    /// <summary>
    /// Each member has a block with its name, map and position. No members are a valid message, too.
    /// </summary>
    [Test]
    public async Task PositionsAreSentAsync()
    {
        var manager = new PlugInManager(null, new NullLoggerFactory(), null, null);
        var gameContext = new Mock<IGameServerContext>();
        gameContext.Setup(c => c.PersistenceContextProvider).Returns(new Mock<IPersistenceContextProvider>().Object);
        gameContext.Setup(c => c.Configuration).Returns(new GameConfiguration());
        gameContext.Setup(c => c.PlugInManager).Returns(manager);
        gameContext.Setup(c => c.FeaturePlugIns).Returns(new FeaturePlugInContainer(manager));
        gameContext.Setup(c => c.LoggerFactory).Returns(new NullLoggerFactory());
        var (player, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer(gameContext.Object, OpenSourceClient);
        var view = new PartyPositionsExtendedPlugIn(player);

        await view.UpdatePartyPositionsAsync([
            new PartyMemberPosition(Mock.Of<IPartyMember>(m => m.Name == "Knight"), 3, new Point(174, 9)),
            new PartyMemberPosition(Mock.Of<IPartyMember>(m => m.Name == "TenLetters"), 63, new Point(255, 0)),
        ]).ConfigureAwait(false);
        await view.UpdatePartyPositionsAsync([]).ConfigureAwait(false);

        byte[] expected =
        [
            0xC2, 0, 31, 0xFE, 2,
            .. Encoding.ASCII.GetBytes("Knight\0\0\0\0"), 3, 174, 9,
            .. Encoding.ASCII.GetBytes("TenLetters"), 63, 255, 0,
            0xC2, 0, 5, 0xFE, 0,
        ];
        Assert.That(output.ToArray(), Is.EqualTo(expected));
    }
}
