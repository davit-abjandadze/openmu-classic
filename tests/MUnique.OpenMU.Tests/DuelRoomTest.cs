// <copyright file="DuelRoomTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Duel;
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

    /// <summary>
    /// Tests that a duel request which nobody answered ends when one of both leaves the world.
    /// Otherwise, the room would stay occupied until the server restarts, and the other player couldn't fight anymore.
    /// </summary>
    /// <param name="requesterLeaves">Whether the requester leaves; otherwise, it's the requested player.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async Task LeavingFreesRequestedRoomAsync(bool requesterLeaves)
    {
        var (gameContext, players) = await CreateDuelistsAsync().ConfigureAwait(false);
        var (requester, opponent, third) = (players[0], players[1], players[2]);
        await new DuelActions().HandleDuelRequestAsync(requester, opponent).ConfigureAwait(false);
        Assert.That(opponent.DuelRoom, Is.Not.Null.And.SameAs(requester.DuelRoom));

        var (leaving, staying) = requesterLeaves ? (requester, opponent) : (opponent, requester);
        await leaving.SetSelectedCharacterAsync(null).ConfigureAwait(false);

        Assert.That(leaving.DuelRoom, Is.Null);
        Assert.That(staying.DuelRoom, Is.Null);
        Assert.That(await gameContext.DuelRoomManager.GetFreeDuelRoomAsync(staying, third).ConfigureAwait(false), Is.Not.Null);
    }

    /// <summary>Tests that a duel request ends by itself when nobody answers it, and that a late answer doesn't start the duel.</summary>
    [Test]
    public async Task UnansweredRequestExpiresAsync()
    {
        var (gameContext, players) = await CreateDuelistsAsync().ConfigureAwait(false);
        var (requester, opponent, third) = (players[0], players[1], players[2]);
        var actions = new DuelActions(TimeSpan.FromMilliseconds(50));
        await actions.HandleDuelRequestAsync(requester, opponent).ConfigureAwait(false);
        Assert.That(() => requester.DuelRoom, Is.Null.After(5000, 20));
        Assert.That(() => opponent.DuelRoom, Is.Null.After(5000, 20));

        await actions.HandleDuelResponseAsync(opponent, requester, true).ConfigureAwait(false);
        Assert.That(opponent.DuelRoom, Is.Null);
        Assert.That(() => ((GameContext)gameContext).DuelRoomManager.HasFreeRoom, Is.True.After(5000, 20));
        Assert.That(await gameContext.DuelRoomManager.GetFreeDuelRoomAsync(opponent, third).ConfigureAwait(false), Is.Not.Null);
    }

    /// <summary>Tests that an accepted request doesn't expire afterwards.</summary>
    [Test]
    public async Task AcceptedRequestDoesNotExpireAsync()
    {
        var (gameContext, players) = await CreateDuelistsAsync().ConfigureAwait(false);
        var room = (await gameContext.DuelRoomManager.GetFreeDuelRoomAsync(players[0], players[1]).ConfigureAwait(false))!;
        players[0].DuelRoom = players[1].DuelRoom = room;
        room.State = DuelState.DuelRequested;
        Assert.That(room.TryCloseRequest(), Is.True, "The answer closes the request.");
        await room.ExpireRequestAsync(TimeSpan.Zero).ConfigureAwait(false);

        Assert.That(room.TryCloseRequest(), Is.False);
        Assert.That(players[0].DuelRoom, Is.SameAs(room));
        Assert.That(room.State, Is.EqualTo(DuelState.DuelRequested));
    }

    /// <summary>Creates three players who can duel each other, for whom only one room exists.</summary>
    private static async ValueTask<(IGameContext GameContext, Player[] Players)> CreateDuelistsAsync()
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        var players = new Player[3];
        for (var i = 0; i < players.Length; i++)
        {
            players[i] = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
            await players[i].PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        }

        var duelConfiguration = new Mock<DuelConfiguration>();
        duelConfiguration.Setup(c => c.DuelAreas).Returns([new DuelArea()]);
        ((GameContext)gameContext).DuelRoomManager = new DuelRoomManager(duelConfiguration.Object);
        return (gameContext, players);
    }
}
