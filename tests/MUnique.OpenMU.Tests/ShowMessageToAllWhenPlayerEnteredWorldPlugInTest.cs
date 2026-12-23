// <copyright file="ShowMessageToAllWhenPlayerEnteredWorldPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Tests for the <see cref="ShowMessageToAllWhenPlayerEnteredWorldPlugIn"/>.
/// </summary>
[TestFixture]
public class ShowMessageToAllWhenPlayerEnteredWorldPlugInTest
{
    /// <summary>
    /// The others are told about a player who enters the game, but not about an offline session, which starts when its player leaves.
    /// </summary>
    /// <param name="isOfflineSession">If set to <c>true</c>, the character belongs to an offline session.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async Task OnlyArrivingPlayersAreAnnouncedAsync(bool isOfflineSession)
    {
        await using var game = (GameContext)GameContextTestHelper.CreateGameContext();
        var watcher = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        await game.AddPlayerAsync(watcher).ConfigureAwait(false);
        var player = isOfflineSession
            ? await PlayerTestHelper.CreateOfflineLevelingPlayerAsync(game).ConfigureAwait(false)
            : await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        player.SelectedCharacter!.Name = "Knight";

        await new ShowMessageToAllWhenPlayerEnteredWorldPlugIn().PlayerStateChangedAsync(player, PlayerState.CharacterSelection, PlayerState.EnteredWorld).ConfigureAwait(false);

        Mock.Get(watcher.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Verify(v => v.ShowMessageAsync("Knight entered the game.", MessageType.BlueNormal), isOfflineSession ? Times.Never : Times.Once);
    }
}
