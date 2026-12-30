// <copyright file="ClassicMapNpcs.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;

/// <summary>
/// Places the additional NPCs of the classic server:
/// <list type="bullet">
///   <item>Lahap stands next to the Safety Guardian of Devias, at the exit of the town, and next to the one of Noria.</item>
///   <item>The first floor of the Lost Tower, Atlans and Tarkan get a Safety Guardian, Potion Girl Amy and Lahap,
///     where their warps arrive.</item>
///   <item>Aida gets the same three NPCs next to the place where players arrive.</item>
///   <item>Marlon stands in Devias. He gives the quests of the second classes: Gain Hero Status, and for the Blade Knight
///     the Secret of the Dark Stone, which unlocks the combo.</item>
///   <item>Thompson the Merchant, the medal merchant of Lorencia, also stands next to Lahap in Devias and Noria,
///     so players can spend their silver medals in every town.</item>
/// </list>
/// </summary>
/// <remarks>
/// The Season 6 data places Lahap in the north of Devias (193, 13), far away from the Safety Guardian,
/// so this spawn is moved. The Season 6 data has no NPCs in the Lost Tower, Atlans and Tarkan; version 0.75 had the
/// Safety Guardian and Potion Girl Amy in the Lost Tower and the Safety Guardian in Atlans, on the same coordinates.
/// The game client loads the models of these NPCs on any map.
/// The Season 6 data lets Marlon wander between Devias and Noria, and the classic data didn't place him at all.
/// Here he stands on the place of his Season 6 spawn in Devias, without wandering, so players find him;
/// his other spawns, e.g. the wandering spawn in Noria of a database which was created with the Season 6 spawns, are removed.
/// </remarks>
public static class ClassicMapNpcs
{
    private const short SafetyGuardianNumber = 240;

    private const short PotionGirlAmyNumber = 253;

    private const short LahapNumber = 256;

    private const short MarlonNumber = 229;

    private const short ThompsonNumber = 231;

    /// <summary>
    /// Gets the spawns of the NPCs.
    /// </summary>
    internal static IReadOnlyList<NpcSpawn> Spawns { get; } =
    [
        // The Lahap spawn of the Season 6 data, moved next to the Safety Guardian (218, 63) above the way out of the town.
        new(Version075.Maps.Devias.Number, 34, LahapNumber, 221, 63, Direction.South),

        // Next to the Safety Guardian (172, 96).
        new(Version075.Maps.Noria.Number, 17, LahapNumber, 175, 96, Direction.South),

        // The spawn of the Season 6 data, which the classic data left out.
        new(Version075.Maps.Devias.Number, 39, MarlonNumber, 197, 48, Direction.SouthEast),

        // The medal merchant of Lorencia, see ClassicMedalMerchant, next to Lahap at the vaults of Devias and Noria.
        new(Version075.Maps.Devias.Number, 45, ThompsonNumber, 224, 63, Direction.South),
        new(Version075.Maps.Noria.Number, 18, ThompsonNumber, 178, 96, Direction.South),

        new(Version075.Maps.LostTower.Number, 1, PotionGirlAmyNumber, 207, 76, Direction.SouthWest),
        new(Version075.Maps.LostTower.Number, 2, SafetyGuardianNumber, 201, 76, Direction.SouthEast),
        new(Version075.Maps.LostTower.Number, 3, LahapNumber, 204, 76, Direction.South),

        new(Version075.Maps.Atlans.Number, 1, SafetyGuardianNumber, 23, 17, Direction.SouthWest),
        new(Version075.Maps.Atlans.Number, 2, PotionGirlAmyNumber, 20, 17, Direction.South),
        new(Version075.Maps.Atlans.Number, 3, LahapNumber, 26, 17, Direction.South),

        // Just south of the spawn gate (187-203, 63-69).
        new(Version095d.Maps.Tarkan.Number, 1, SafetyGuardianNumber, 192, 72, Direction.South),
        new(Version095d.Maps.Tarkan.Number, 2, LahapNumber, 195, 72, Direction.South),
        new(Version095d.Maps.Tarkan.Number, 3, PotionGirlAmyNumber, 198, 72, Direction.South),

        // In the bay of the safezone below the spawn gate (82-87, 8-14). The numbers 1 and 2 belong to Osbourne and Jerridon, see ClassicAida.
        new(ClassicAida.MapNumber, 3, PotionGirlAmyNumber, 80, 15, Direction.South),
        new(ClassicAida.MapNumber, 4, SafetyGuardianNumber, 82, 15, Direction.South),
        new(ClassicAida.MapNumber, 5, LahapNumber, 84, 15, Direction.South),
    ];

    /// <summary>
    /// Applies the NPC spawns. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(IContext context, GameConfiguration gameConfiguration)
    {
        foreach (var npcSpawn in Spawns)
        {
            ApplySpawn(context, gameConfiguration, npcSpawn);
        }

        RemoveOtherSpawns(gameConfiguration, MarlonNumber);
    }

    /// <summary>
    /// Applies the NPC spawns of one map only. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="mapNumber">The number of the map.</param>
    internal static void ApplyMap(IContext context, GameConfiguration gameConfiguration, short mapNumber)
    {
        foreach (var npcSpawn in Spawns.Where(s => s.MapNumber == mapNumber))
        {
            ApplySpawn(context, gameConfiguration, npcSpawn);
        }
    }

    /// <summary>
    /// Removes the spawns of an NPC which aren't part of the <see cref="Spawns"/>.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="npcNumber">The number of the NPC.</param>
    private static void RemoveOtherSpawns(GameConfiguration gameConfiguration, short npcNumber)
    {
        var ids = Spawns.Where(s => s.NpcNumber == npcNumber).Select(s => s.GetId()).ToHashSet();
        foreach (var map in gameConfiguration.Maps)
        {
            foreach (var obsolete in map.MonsterSpawns.Where(s => s.MonsterDefinition?.Number == npcNumber && !ids.Contains(s.GetId())).ToList())
            {
                map.MonsterSpawns.Remove(obsolete);
            }
        }
    }

    private static void ApplySpawn(IContext context, GameConfiguration gameConfiguration, NpcSpawn npcSpawn)
    {
        if (gameConfiguration.Monsters.FirstOrDefault(m => m.Number == npcSpawn.NpcNumber) is not { } npc
            || gameConfiguration.Maps.FirstOrDefault(m => m.Number == npcSpawn.MapNumber && m.Discriminator == 0) is not { } map)
        {
            return;
        }

        var id = npcSpawn.GetId();
        var spawn = map.MonsterSpawns.FirstOrDefault(s => s.GetId() == id);
        if (spawn is null)
        {
            spawn = context.CreateNew<MonsterSpawnArea>();
            spawn.SetGuid(id);
            map.MonsterSpawns.Add(spawn);
        }

        spawn.GameMap = map;
        spawn.MonsterDefinition = npc;
        spawn.Quantity = 1;
        spawn.Direction = npcSpawn.Direction;
        spawn.SpawnTrigger = SpawnTrigger.Automatic;
        spawn.X1 = npcSpawn.X;
        spawn.X2 = npcSpawn.X;
        spawn.Y1 = npcSpawn.Y;
        spawn.Y2 = npcSpawn.Y;
    }

    /// <summary>
    /// The spawn of an NPC on a single coordinate.
    /// </summary>
    /// <param name="MapNumber">The number of the map.</param>
    /// <param name="SpawnNumber">The number of the spawn on the map, which makes up its identifier.</param>
    /// <param name="NpcNumber">The number of the NPC.</param>
    /// <param name="X">The x coordinate.</param>
    /// <param name="Y">The y coordinate.</param>
    /// <param name="Direction">The direction which the NPC faces.</param>
    internal readonly record struct NpcSpawn(byte MapNumber, short SpawnNumber, short NpcNumber, byte X, byte Y, Direction Direction)
    {
        /// <summary>
        /// Gets the identifier of the monster spawn.
        /// </summary>
        /// <returns>The identifier.</returns>
        public Guid GetId() => GuidHelper.CreateGuid<MonsterSpawnArea>(this.MapNumber, this.SpawnNumber);
    }
}
