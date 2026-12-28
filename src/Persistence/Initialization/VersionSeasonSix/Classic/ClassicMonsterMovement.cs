// <copyright file="ClassicMonsterMovement.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;

/// <summary>
/// Lets the monsters of the classic server stand still while they have no target.
/// In the original data, they walk up to six tiles at random, and 50 in the Chaos Castle.
/// </summary>
/// <remarks>
/// It only limits the random steps: a monster still walks to a player in its view range. Guards are no monsters
/// and keep their range.
/// </remarks>
public static class ClassicMonsterMovement
{
    /// <summary>
    /// The maximum <see cref="MonsterDefinition.MoveRange"/> of the monsters.
    /// </summary>
    public const byte MaximumMoveRange = 0;

    /// <summary>
    /// Limits the move range of all monsters. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="maximumMoveRange">The maximum move range.</param>
    public static void Apply(GameConfiguration gameConfiguration, byte maximumMoveRange = MaximumMoveRange)
    {
        foreach (var monster in gameConfiguration.Monsters.Where(m => m.ObjectKind == NpcObjectKind.Monster && m.MoveRange > maximumMoveRange))
        {
            monster.MoveRange = maximumMoveRange;
        }
    }
}
