// <copyright file="RestartOutcome.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// What became of a character which was in the game when the server was restarted.
/// </summary>
public enum RestartOutcome
{
    /// <summary>
    /// The character didn't come back into the game.
    /// </summary>
    NotReturned,

    /// <summary>
    /// The character is in the game again. It wasn't hunting automatically before the restart.
    /// </summary>
    Returned,

    /// <summary>
    /// The character is in the game again, but it doesn't hunt automatically anymore.
    /// </summary>
    ReturnedWithoutHunting,

    /// <summary>
    /// The character is in the game again and goes on hunting automatically.
    /// </summary>
    HuntingGoesOn,
}
