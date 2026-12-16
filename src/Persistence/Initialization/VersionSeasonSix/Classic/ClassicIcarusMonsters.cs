// <copyright file="ClassicIcarusMonsters.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;

/// <summary>
/// The original stats of the strongest normal monsters of Icarus. They were stronger for a while
/// (four times the damage, attack rate and defense rate, twice the health and defense), so databases
/// of that time have to get the original values back.
/// </summary>
/// <remarks>
/// Drakan and Alpha Crust are also used in the Devil Square.
/// </remarks>
public static class ClassicIcarusMonsters
{
    /// <summary>
    /// Gets the monsters with their original stats, which are the same as in <see cref="Version095d.Maps.Icarus"/>.
    /// </summary>
    public static IReadOnlyList<(short MonsterNumber, string Name, ClassicBosses.BossStrength Strength)> Monsters { get; } =
    [
        (72, "Phantom Knight", new(41_000, 560, 610, 425, 690, 270)),
        (73, "Drakan", new(29_000, 425, 480, 305, 570, 210)),
        (74, "Alpha Crust", new(34_500, 489, 540, 360, 620, 240)),
        (75, "Great Drakan", new(50_000, 650, 700, 495, 800, 305)),
    ];

    /// <summary>
    /// Applies the stats to the monster definitions. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(IContext context, GameConfiguration gameConfiguration)
    {
        foreach (var (number, _, strength) in Monsters)
        {
            if (gameConfiguration.Monsters.FirstOrDefault(m => m.Number == number) is { } monster)
            {
                ClassicBosses.ApplyStrength(context, gameConfiguration, monster, strength);
            }
        }
    }
}
