// <copyright file="ClassicMonsterMovement.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;

/// <summary>
/// Lets the monsters of the classic server walk at most one tile at a time while they have no target.
/// In the original data, it's up to six tiles, and 50 in the Chaos Castle.
/// </summary>
/// <remarks>
/// It only limits the random steps: a monster still walks to a player in its view range. Guards are no monsters
/// and keep their range, and monsters which don't move at all keep standing still.
/// </remarks>
public static class ClassicMonsterMovement
{
    /// <summary>
    /// The maximum <see cref="MonsterDefinition.MoveRange"/> of the monsters.
    /// </summary>
    public const byte MaximumMoveRange = 1;

    /// <summary>
    /// Limits the move range of all monsters. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(GameConfiguration gameConfiguration)
    {
        foreach (var monster in gameConfiguration.Monsters.Where(m => m.ObjectKind == NpcObjectKind.Monster && m.MoveRange > MaximumMoveRange))
        {
            monster.MoveRange = MaximumMoveRange;
        }
    }
}
