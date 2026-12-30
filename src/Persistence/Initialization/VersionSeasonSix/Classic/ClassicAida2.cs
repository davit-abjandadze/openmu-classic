// <copyright file="ClassicAida2.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// Opens the second part of the map Aida (Aida 2) on the classic server as a hunting area with stronger monsters:
/// <list type="bullet">
///   <item>Its original monsters Bloody Orc, Bloody Death Rider, Bloody Golem and Bloody Witch Queen are activated, although they are newer (Season 5).</item>
///   <item>They drop the same as their counterparts in the first part, and additionally the high sets, which only these red monsters drop, see <see cref="ClassicAida"/>.
///     Because of their level (114 to 120), they would otherwise drop much higher items, e.g. gloves and boots of the level 380 sets.</item>
///   <item>The warp to Aida 2 is offered. The area has no safezone; whoever dies returns to the town of Aida.</item>
///   <item>It gets its own farm spots, see <see cref="ClassicFarmSpots"/>.</item>
/// </list>
/// </summary>
/// <remarks>
/// Both parts belong to the same map, so the excellent drop levels of the map apply here, too.
/// </remarks>
public static class ClassicAida2
{
    /// <summary>
    /// The index of the warp to Aida 2.
    /// </summary>
    public const int WarpIndex = 27;

    /// <summary>
    /// The monsters of Aida 2, and their counterparts of the first part whose drops they have:
    /// Bloody Orc (Forest Orc), Bloody Death Rider (Death Rider), Bloody Golem (Blue Golem) and Bloody Witch Queen (Witch Queen).
    /// </summary>
    public static readonly IReadOnlyDictionary<short, short> Monsters = new Dictionary<short, short>
    {
        [549] = 307,
        [550] = 306,
        [551] = 305,
        [552] = 304,
    };

    /// <summary>
    /// Opens Aida 2. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <remarks>
    /// The farm spots and the drop levels are not part of it, see <see cref="ClassicFarmSpots"/> and <see cref="CreateDropLevels"/>.
    /// The first part has to be open already, see <see cref="ClassicAida"/>.
    /// </remarks>
    public static void Apply(GameConfiguration gameConfiguration)
    {
        var highSets = gameConfiguration.DropItemGroups.FirstOrDefault(g => g.GetId() == ClassicAida.GetHighSetDropGroupId());
        foreach (var monster in gameConfiguration.Monsters.Where(m => Monsters.ContainsKey(m.Number)))
        {
            monster.IsActive = true;
            monster.RespawnDelay = ClassicMonsterRespawn.RespawnDelay;
            monster.MoveRange = Math.Min(monster.MoveRange, ClassicMonsterMovement.MaximumMoveRange);
            if (highSets is not null && !monster.DropItemGroups.Contains(highSets))
            {
                monster.DropItemGroups.Add(highSets);
            }
        }

        foreach (var warp in gameConfiguration.WarpList.Where(w => w.Index == WarpIndex && w.Gate?.Map?.Number == ClassicAida.MapNumber))
        {
            warp.IsWarpable = true;
        }
    }

    /// <summary>
    /// Creates the drop levels of the monsters of Aida 2, which are the levels of their counterparts in the first part.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <returns>The drop levels for the <see cref="MonsterDropLevelsPlugIn"/>.</returns>
    internal static IEnumerable<MonsterDropLevelsConfiguration.MonsterDropLevel> CreateDropLevels(GameConfiguration gameConfiguration)
    {
        foreach (var (number, counterpartNumber) in Monsters)
        {
            if (gameConfiguration.Monsters.FirstOrDefault(m => m.Number == counterpartNumber) is { } counterpart)
            {
                yield return new() { MonsterNumber = number, DropLevel = (int)counterpart[Stats.Level] };
            }
        }
    }
}
