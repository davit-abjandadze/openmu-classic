// <copyright file="ClassicArenaSpawnGate.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Maps;

/// <summary>
/// Configures separate Arena arrivals for the warp list and for respawning.
/// </summary>
/// <remarks>
/// The soccer gates remain available to the event but must not be selected for ordinary respawns.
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
    /// Sets the warp destination and the ordinary respawn gate.
    /// </summary>
    /// <param name="context">The persistence context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(IContext context, GameConfiguration gameConfiguration)
    {
        foreach (var map in gameConfiguration.Maps.Where(map => map is { Number: Arena.Number, Discriminator: 0 }))
        {
            foreach (var gate in map.ExitGates)
            {
                var bounds = (gate.X1, gate.Y1, gate.X2, gate.Y2);
                if (bounds == OriginalArea || bounds == Area)
                {
                    (gate.X1, gate.Y1, gate.X2, gate.Y2) = Area;
                    gate.IsSpawnGate = false;
                }
                else if (bounds is (107, 114, 107, 114) or (107, 115, 107, 115))
                {
                    gate.IsSpawnGate = false;
                }
            }

            var respawn = map.ExitGates.FirstOrDefault(g => (g.X1, g.Y1, g.X2, g.Y2) == (62, 121, 62, 121));
            if (respawn is null)
            {
                respawn = context.CreateNew<ExitGate>();
                respawn.Map = map;
                (respawn.X1, respawn.Y1, respawn.X2, respawn.Y2) = (62, 121, 62, 121);
                map.ExitGates.Add(respawn);
            }

            respawn.IsSpawnGate = true;
        }
    }
}
