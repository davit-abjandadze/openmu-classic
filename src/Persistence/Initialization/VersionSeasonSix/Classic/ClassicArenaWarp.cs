// <copyright file="ClassicArenaWarp.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Maps;

/// <summary>
/// Raises the level requirement of the warp (M window) into the Arena on the classic server.
/// </summary>
public static class ClassicArenaWarp
{
    /// <summary>
    /// The level which is required to warp into the Arena. The original data requires level 50.
    /// </summary>
    internal const int LevelRequirement = 250;

    /// <summary>
    /// Sets the level requirement of the warps into the Arena.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(GameConfiguration gameConfiguration)
    {
        foreach (var warp in gameConfiguration.WarpList.Where(warp => warp.Gate?.Map?.Number == Arena.Number))
        {
            warp.LevelRequirement = LevelRequirement;
        }
    }
}
