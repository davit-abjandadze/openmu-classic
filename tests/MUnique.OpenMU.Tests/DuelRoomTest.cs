// <copyright file="DuelRoomTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Views.Duel;

/// <summary>
/// Tests for the <see cref="DuelRoom"/>.
/// </summary>
[TestFixture]
public class DuelRoomTest
{
    /// <summary>
    /// Tests that a duel which is finished by reaching the maximum score ends the duel on the clients of both duelists,
    /// so that they leave their duel mode, and that the duelists are no longer in the duel room.
    /// </summary>
    [Test]
    public async Task FinishedDuelEndsDuelOnClientsAsync()
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        var requester = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        var opponent = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        var map = requester.CurrentMap!.Definition;
        var area = new DuelArea
        {
            FirstPlayerGate = new ExitGate { Map = map },
            SecondPlayerGate = new ExitGate { Map = map },
        };

        var duelConfiguration = new Mock<DuelConfiguration>();
        duelConfiguration.Setup(c => c.DuelAreas).Returns(new List<DuelArea> { area });
        ((GameContext)gameContext).DuelRoomManager = new DuelRoomManager(duelConfiguration.Object);
        var duelRoom = (await gameContext.DuelRoomManager.GetFreeDuelRoomAsync(requester, opponent).ConfigureAwait(false))!;
        duelRoom.State = DuelState.DuelAccepted;
        requester.DuelRoom = duelRoom;
        opponent.DuelRoom = duelRoom;

        var duelTask = duelRoom.RunDuelAsync();
        while (duelRoom.State is not DuelState.DuelStarted)
        {
            Assert.That(duelTask.IsCompleted, Is.False, "The duel ended before it started.");
            await Task.Delay(100).ConfigureAwait(false);
        }

        duelRoom.ScoreRequester = 10;
        await duelTask.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);

        Mock.Get(requester.ViewPlugIns.GetPlugIn<IDuelEndedPlugIn>()!).Verify(p => p.DuelEndedAsync(), Times.AtLeastOnce);
        Mock.Get(opponent.ViewPlugIns.GetPlugIn<IDuelEndedPlugIn>()!).Verify(p => p.DuelEndedAsync(), Times.AtLeastOnce);
        Assert.That(requester.DuelRoom, Is.Null);
        Assert.That(opponent.DuelRoom, Is.Null);
    }
}
