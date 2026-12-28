// <copyright file="TownMoveResult.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// The result of <see cref="IGameServer.MoveCharacterToTownAsync"/>.
/// </summary>
public enum TownMoveResult
{
    /// <summary>
    /// The account isn't in the game (anymore), so the saved character can be moved.
    /// </summary>
    NotInGame,

    /// <summary>
    /// The character was in the game and is on its way to the town.
    /// </summary>
    Moved,

    /// <summary>
    /// The character is in the game, but can't leave its place right now, e.g. because of an event, a duel or a trade.
    /// </summary>
    Busy,

    /// <summary>
    /// The account is in the game, but not with this character.
    /// </summary>
    OtherCharacter,
}
