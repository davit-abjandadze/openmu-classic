// <copyright file="ClassicMonsterRespawn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;

/// <summary>
/// Lets all normal monsters of the hunting maps of the classic server respawn after the same delay of 10 seconds,
/// whatever their level. In the original data, the delays differ between 8 and 30 seconds.
/// </summary>
/// <remarks>
/// The mini bosses Ice Queen and Gorgon and the bosses (see <see cref="ClassicBosses"/>) keep their longer delays.
/// A monster definition is shared by all maps, so a monster of a hunting map which also appears in an event
/// (e.g. Drakan in the Devil Square) respawns after 10 seconds there, too, unless the event has its own delay
/// (see <see cref="ClassicEvents.DevilSquareRespawnDelay"/>).
/// </remarks>
public static class ClassicMonsterRespawn
{
    /// <summary>
    /// The respawn delay of the monsters.
    /// </summary>
    public static readonly TimeSpan RespawnDelay = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets the numbers of the hunting maps: Lorencia, Dungeon, Devias, Noria, Lost Tower, Arena, Atlans, Tarkan, Icarus and Aida.
    /// </summary>
    public static IReadOnlyList<short> MapNumbers { get; } = [0, 1, 2, 3, 4, 6, 7, 8, 10, ClassicAida.MapNumber];

    /// <summary>
    /// Gets the numbers of the mini bosses Gorgon (18) and Ice Queen (25), which keep their delays.
    /// </summary>
    public static IReadOnlyList<short> MiniBossNumbers { get; } = [18, 25];

    /// <summary>
    /// Gets the monsters whose respawn delay is set: the monsters which spawn automatically on the hunting maps,
    /// except the mini bosses and bosses.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <returns>The monsters.</returns>
    public static IEnumerable<MonsterDefinition> GetMonsters(GameConfiguration gameConfiguration)
    {
        var excluded = ClassicBosses.Bosses.Select(b => b.MonsterNumber).Concat(MiniBossNumbers).ToHashSet();
        return gameConfiguration.Maps
            .Where(map => MapNumbers.Contains(map.Number))
            .SelectMany(map => map.MonsterSpawns)
            .Where(spawn => spawn.SpawnTrigger == SpawnTrigger.Automatic)
            .Select(spawn => spawn.MonsterDefinition)
            .OfType<MonsterDefinition>()
            .Where(monster => monster.ObjectKind == NpcObjectKind.Monster && !excluded.Contains(monster.Number))
            .Distinct();
    }

    /// <summary>
    /// Sets the respawn delay of the monsters. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(GameConfiguration gameConfiguration)
    {
        foreach (var monster in GetMonsters(gameConfiguration).ToList())
        {
            monster.RespawnDelay = RespawnDelay;
        }
    }
}
