// <copyright file="FarmCharacterState.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// What a character does at the moment, seen by its player outside of the game.
/// </summary>
public enum FarmCharacterState
{
    /// <summary>
    /// The character isn't in the game.
    /// </summary>
    NotInGame,

    /// <summary>
    /// The character is in the game, but doesn't hunt automatically.
    /// </summary>
    Idle,

    /// <summary>
    /// The character hunts with the MU Helper.
    /// </summary>
    Hunting,

    /// <summary>
    /// The character hunts without its game client.
    /// </summary>
    HuntingOffline,

    /// <summary>
    /// The character is on its way back to a hunting ground.
    /// </summary>
    Returning,
}
