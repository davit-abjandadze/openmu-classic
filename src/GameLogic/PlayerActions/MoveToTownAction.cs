// <copyright file="MoveToTownAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions;

using MUnique.OpenMU.DataModel.Configuration;

/// <summary>
/// Moves a character to the safezone of Lorencia when its owner asks for it outside of the game, e.g. because
/// the character is stuck. It's free and has no requirements.
/// </summary>
public class MoveToTownAction
{
    private const short LorenciaMapNumber = 0;

    /// <summary>
    /// Moves a saved character, which isn't in the game. The caller has to save it.
    /// </summary>
    /// <param name="character">The character.</param>
    /// <param name="configuration">The game configuration.</param>
    /// <returns><c>true</c>, if the character was moved; <c>false</c>, if there is no such town.</returns>
    public bool TryMoveSavedCharacter(DataModel.Entities.Character character, GameConfiguration configuration)
    {
        if (GetTownGate(configuration) is not { Map: { } town } gate)
        {
            return false;
        }

        var point = gate.GetRandomWalkablePoint(new GameMapTerrain(town));
        character.CurrentMap = town;
        character.PositionX = point.X;
        character.PositionY = point.Y;
        return true;
    }

    /// <summary>
    /// Moves a player who is in the game.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns><c>true</c>, if the player was moved; <c>false</c>, if it can't leave its place right now.</returns>
    /// <remarks>
    /// A player whose client still loads another map can be moved, too: that's how a client looks like which got stuck there.
    /// </remarks>
    public async ValueTask<bool> TryMoveAsync(Player player)
    {
        var state = player.PlayerState.CurrentState;
        if ((state != PlayerState.EnteredWorld && state != PlayerState.ChangingMap)
            || (state == PlayerState.EnteredWorld && !player.IsAlive)
            || player.IsTeleporting
            || player.CurrentMiniGame is not null
            || player.DuelRoom is not null
            || player.OlympiadReturn is not null
            || GetTownGate(player.GameContext.Configuration) is not { } gate)
        {
            return false;
        }

        player.Logger.LogInformation("The owner of character {Character} moves it from {Map} to Lorencia.", player.Name, player.SelectedCharacter?.CurrentMap);
        await player.WarpToAsync(gate).ConfigureAwait(false);
        return true;
    }

    private static ExitGate? GetTownGate(GameConfiguration configuration)
        => configuration.Maps.FirstOrDefault(map => map is { Number: LorenciaMapNumber, IsActive: true })?.GetSafezoneGate();
}
