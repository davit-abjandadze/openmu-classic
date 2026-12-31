// <copyright file="FarmReturnPlace.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// A hunting ground to which a player can send a character back.
/// </summary>
/// <param name="Number">The number, which is never used for another place of the character; <see cref="LastPlaceNumber"/> for the last hunting ground.</param>
/// <param name="Name">The name which the player gave, or the one of the map.</param>
/// <param name="MapName">The name of the map.</param>
/// <param name="X">The x-coordinate.</param>
/// <param name="Y">The y-coordinate.</param>
public sealed record FarmReturnPlace(int Number, string Name, string MapName, byte X, byte Y)
{
    /// <summary>
    /// The number of the place where the character hunted last. The server remembers it without the help of the player.
    /// </summary>
    public const int LastPlaceNumber = 0;
}
