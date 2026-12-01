// <copyright file="ClassicArenaSpawnGate.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Maps;

/// <summary>
/// Moves the main spawn gate of the Arena, where the characters appear after a warp to the Arena or a death in it,
/// to the west of the battle field.
/// </summary>
/// <remarks>
/// The other two spawn gates of the Arena are the gates of the battle soccer field, whose tiles are blocked.
/// The game server prefers a walkable spawn gate (<c>GetSafezoneGate</c> of the game logic), so this one is the
/// gate which is actually used.
/// </remarks>
public static class ClassicArenaSpawnGate
{
    /// <summary>
    /// The area of the gate in the original data.
    /// </summary>
    internal static readonly (byte X1, byte Y1, byte X2, byte Y2) OriginalArea = (101, 115, 103, 117);

    /// <summary>
    /// The area of the gate on the classic server.
    /// </summary>
    internal static readonly (byte X1, byte Y1, byte X2, byte Y2) Area = (61, 114, 65, 116);

    /// <summary>
    /// Moves the gate. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(GameConfiguration gameConfiguration)
    {
        foreach (var map in gameConfiguration.Maps.Where(map => map is { Number: Arena.Number, Discriminator: 0 }))
        {
            if (map.ExitGates.FirstOrDefault(g => g is { IsSpawnGate: true } && (g.X1, g.Y1, g.X2, g.Y2) == OriginalArea) is { } gate)
            {
                (gate.X1, gate.Y1, gate.X2, gate.Y2) = Area;
            }
        }
    }
}
