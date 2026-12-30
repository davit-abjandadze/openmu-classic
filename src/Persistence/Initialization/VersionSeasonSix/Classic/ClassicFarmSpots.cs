// <copyright file="ClassicFarmSpots.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Maps;

/// <summary>
/// Creates the farm spots of the classic server: many tiny areas in which a few monsters of the same kind stand
/// on one place, so that players can stand next to them and kill them without walking around.
/// </summary>
/// <remarks>
/// Each map from Lorencia to Icarus, and Aida, gets up to <see cref="SpotsPerMap"/> spots of <see cref="MonstersPerSpot"/> monsters.
/// The spots are shared round-robin by the normal monsters of the map, sorted by level. A spot is placed
/// in or next to the area where its monster lives anyway, on a square of walkable tiles outside of the safezone,
/// as far as possible from the other spots and not too near to the safezone.
/// The second part of Aida gets the same number of spots for its own monsters, see <see cref="ClassicAida2"/>.
/// Additionally, there are the <see cref="FixedSpots"/>, which were chosen by hand.
/// The spots are normal monster spawn areas, so they can be adjusted in the map editor of the admin panel.
/// </remarks>
public static class ClassicFarmSpots
{
    /// <summary>
    /// The number of spots per map.
    /// </summary>
    public const int SpotsPerMap = 35;

    /// <summary>
    /// The number of monsters of a spot.
    /// </summary>
    public const short MonstersPerSpot = 8;

    /// <summary>
    /// The distance between the centre and the border of the square of a spot, so it's 3 x 3 tiles big.
    /// </summary>
    public const int Radius = 1;

    /// <summary>
    /// The minimum number of walkable tiles outside of the safezone in the square of a spot.
    /// </summary>
    public const int MinimumFreeTiles = 8;

    /// <summary>
    /// The minimum distance between two spots.
    /// </summary>
    public const int MinimumDistanceBetweenSpots = 6;

    /// <summary>
    /// The minimum distance between a spot and the centre of the safezone.
    /// </summary>
    public const int MinimumDistanceToSafezone = 15;

    /// <summary>
    /// The first number of the monster spawn areas of the spots, so that their identifiers don't collide with the original spawns.
    /// </summary>
    public const short FirstSpawnNumber = 0x0F00;

    /// <summary>
    /// The numbers of the maps which get farm spots: Lorencia, Dungeon, Devias, Noria, Lost Tower, Atlans, Tarkan, Icarus and Aida.
    /// </summary>
    public static readonly IReadOnlyList<short> MapNumbers = [0, 1, 2, 3, 4, 7, 8, 10, ClassicAida.MapNumber];

    /// <summary>
    /// The first number of the monster spawn areas of the <see cref="FixedSpots"/>.
    /// </summary>
    public const short FirstFixedSpawnNumber = 0x0F80;

    /// <summary>
    /// The farm spots which were chosen by hand, additionally to the automatically placed ones.
    /// Their order must not change, because the identifier of a spawn area depends on the index.
    /// </summary>
    public static readonly IReadOnlyList<FixedSpot> FixedSpots =
    [
        // Devias: Elite Yeti
        new(2, 20, 216, 214),
        new(2, 20, 239, 214),
        new(2, 20, 239, 235),
        new(2, 20, 223, 171),
        new(2, 20, 190, 154),
        new(2, 20, 201, 207),
        new(2, 20, 198, 237),

        // Devias: Yeti
        new(2, 19, 37, 13),
        new(2, 19, 36, 38),
        new(2, 19, 21, 41),

        // Devias: Worm
        new(2, 24, 242, 83),

        // Paths around the enclosed Arena pens: Atlans first, then Tarkan and early Icarus.
        new(Arena.Number, 45, 20, 94), // Bahamut
        new(Arena.Number, 47, 29, 83), // Valkyrie
        new(Arena.Number, 48, 39, 94), // Lizard King
        new(Arena.Number, 45, 19, 75),
        new(Arena.Number, 47, 29, 67),
        new(Arena.Number, 48, 39, 75),
        new(Arena.Number, 62, 12, 49), // Mutant
        new(Arena.Number, 69, 28, 49), // Alquamos
        new(Arena.Number, 60, 46, 49), // Bloody Wolf
        new(Arena.Number, 57, 19, 39), // Iron Wheel
        new(Arena.Number, 70, 29, 31), // Queen Rainer
        new(Arena.Number, 58, 47, 31), // Tantallos
        new(Arena.Number, 48, 65, 94),
        new(Arena.Number, 62, 65, 74),
        new(Arena.Number, 71, 65, 52), // Mega Crust
        new(Arena.Number, 61, 65, 39), // Beam Knight

        // Right path: leave a gap around Hell Maine's spawn at 90/90.
        new(Arena.Number, 47, 91, 115),
        new(Arena.Number, 70, 91, 67),
        new(Arena.Number, 73, 91, 56), // Drakan
        new(Arena.Number, 74, 91, 40), // Alpha Crust
        new(Arena.Number, 72, 91, 25), // Phantom Knight

        // Bottom strip: keep the marked southwest pocket clear.
        new(Arena.Number, 75, 91, 10), // Great Drakan
        new(Arena.Number, 75, 72, 8),
        new(Arena.Number, 72, 55, 7),
        new(Arena.Number, 74, 38, 8),
    ];

    /// <summary>
    /// The first number of the monster spawn areas of the spots in Aida 2.
    /// </summary>
    public const short FirstAida2SpawnNumber = 0x0F40;

    private const int SearchMargin = 4;

    /// <summary>
    /// Adds the farm spots to the maps or updates them. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(IContext context, GameConfiguration gameConfiguration)
    {
        Apply(context, gameConfiguration, MapNumbers.Concat(FixedSpots.Select(s => s.MapNumber)).Distinct());
        ApplyAida2(context, gameConfiguration);
    }

    /// <summary>
    /// Adds or updates the Arena spots in a configuration that already has the other farm spots.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    internal static void ApplyArena(IContext context, GameConfiguration gameConfiguration)
        => Apply(context, gameConfiguration, [Arena.Number]);

    /// <summary>
    /// Adds the spots of Aida only, so that the other maps of an existing database, whose spots may have been changed by hand, stay as they are.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    internal static void ApplyAida(IContext context, GameConfiguration gameConfiguration)
        => Apply(context, gameConfiguration, [ClassicAida.MapNumber]);

    /// <summary>
    /// Adds or updates the spots of Aida 2. The spots of the first part of the map stay as they are, and the new ones keep the distance to them.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    internal static void ApplyAida2(IContext context, GameConfiguration gameConfiguration)
    {
        if (gameConfiguration.Maps.FirstOrDefault(m => m.Number == ClassicAida.MapNumber && m.Discriminator == 0) is not { TerrainData: not null } map)
        {
            return;
        }

        var otherSpots = map.MonsterSpawns
            .Where(s => s.MonsterDefinition is not null && IsFarmSpot(s) && !IsAida2Spot(s))
            .Select(s => new Spot(s.MonsterDefinition!, (s.X1 + s.X2) / 2, (s.Y1 + s.Y2) / 2))
            .ToList();
        var arrival = gameConfiguration.WarpList.FirstOrDefault(w => w.Index == ClassicAida2.WarpIndex && w.Gate?.Map == map)?.Gate;
        var spots = FindSpots(map, otherSpots, arrival, monster => ClassicAida2.Monsters.ContainsKey(monster.Number));
        ApplySpots(context, map, spots, FirstAida2SpawnNumber);
    }

    /// <summary>
    /// Gets the identifier of the monster spawn area of a spot.
    /// </summary>
    /// <param name="mapNumber">The map number.</param>
    /// <param name="spawnNumber">The number of the spawn, beginning with <see cref="FirstSpawnNumber"/>.</param>
    /// <returns>The identifier.</returns>
    internal static Guid GetSpawnId(short mapNumber, short spawnNumber) => GuidHelper.CreateGuid<MonsterSpawnArea>(mapNumber, spawnNumber);

    /// <summary>
    /// Determines whether the spawn area is one of the farm spots.
    /// </summary>
    /// <param name="spawn">The spawn area.</param>
    /// <returns><c>true</c>, if the spawn area is a farm spot.</returns>
    internal static bool IsFarmSpot(MonsterSpawnArea spawn) => GetSpotIndex(spawn, FirstSpawnNumber) >= 0 || IsFixedSpot(spawn) || IsAida2Spot(spawn);

    /// <summary>
    /// Determines whether the spawn area is one of the farm spots of Aida 2.
    /// </summary>
    /// <param name="spawn">The spawn area.</param>
    /// <returns><c>true</c>, if the spawn area is a farm spot of Aida 2.</returns>
    internal static bool IsAida2Spot(MonsterSpawnArea spawn) => spawn.GameMap?.Number == ClassicAida.MapNumber && GetSpotIndex(spawn, FirstAida2SpawnNumber) >= 0;

    /// <summary>
    /// Determines whether the spawn area is one of the <see cref="FixedSpots"/>.
    /// </summary>
    /// <param name="spawn">The spawn area.</param>
    /// <returns><c>true</c>, if the spawn area is a fixed farm spot.</returns>
    internal static bool IsFixedSpot(MonsterSpawnArea spawn)
    {
        var mapNumber = spawn.GameMap?.Number ?? -1;
        var id = spawn.GetId();
        return Enumerable.Range(0, FixedSpots.Count).Any(i => FixedSpots[i].MapNumber == mapNumber && GetSpawnId(mapNumber, (short)(FirstFixedSpawnNumber + i)) == id);
    }

    private static void Apply(IContext context, GameConfiguration gameConfiguration, IEnumerable<short> mapNumbers)
    {
        foreach (var mapNumber in mapNumbers)
        {
            if (gameConfiguration.Maps.FirstOrDefault(m => m.Number == mapNumber && m.Discriminator == 0) is not { TerrainData: not null } map)
            {
                continue;
            }

            var fixedSpots = new List<Spot>();
            for (var index = 0; index < FixedSpots.Count; index++)
            {
                var fixedSpot = FixedSpots[index];
                if (fixedSpot.MapNumber == mapNumber
                    && gameConfiguration.Monsters.FirstOrDefault(m => m.Number == fixedSpot.MonsterNumber) is { } monster)
                {
                    var spot = new Spot(monster, fixedSpot.X, fixedSpot.Y);
                    ApplySpawn(context, map, (short)(FirstFixedSpawnNumber + index), spot);
                    fixedSpots.Add(spot);
                }
            }

            if (!MapNumbers.Contains(mapNumber))
            {
                continue;
            }

            // The monsters of Aida 2 get their own spots, so that the ones of the first part don't change.
            var arrival = map.ExitGates.FirstOrDefault(g => g.IsSpawnGate);
            var spots = FindSpots(map, fixedSpots, arrival, monster => mapNumber != ClassicAida.MapNumber || !ClassicAida2.Monsters.ContainsKey(monster.Number));
            ApplySpots(context, map, spots, FirstSpawnNumber);
        }
    }

    private static void ApplySpots(IContext context, GameMapDefinition map, List<Spot> spots, short firstSpawnNumber)
    {
        for (var index = 0; index < spots.Count; index++)
        {
            ApplySpawn(context, map, (short)(firstSpawnNumber + index), spots[index]);
        }

        // Spots of an earlier version which aren't found anymore.
        foreach (var obsolete in map.MonsterSpawns.Where(s => GetSpotIndex(s, firstSpawnNumber) >= spots.Count).ToList())
        {
            map.MonsterSpawns.Remove(obsolete);
        }
    }

    private static int GetSpotIndex(MonsterSpawnArea spawn, short firstSpawnNumber)
    {
        var mapNumber = spawn.GameMap?.Number ?? -1;
        var id = spawn.GetId();
        for (var index = 0; index < SpotsPerMap; index++)
        {
            if (GetSpawnId(mapNumber, (short)(firstSpawnNumber + index)) == id)
            {
                return index;
            }
        }

        return -1;
    }

    private static List<Spot> FindSpots(GameMapDefinition map, IReadOnlyCollection<Spot> fixedSpots, ExitGate? arrival, Func<MonsterDefinition, bool> isIncluded)
    {
        var terrain = new GameMapTerrain(map);
        var safeX = arrival is null ? -1000 : (arrival.X1 + arrival.X2) / 2;
        var safeY = arrival is null ? -1000 : (arrival.Y1 + arrival.Y2) / 2;
        var bossNumbers = ClassicBosses.Bosses.Select(b => b.MonsterNumber).ToHashSet();

        var monsters = map.MonsterSpawns
            .Where(s => s.SpawnTrigger == SpawnTrigger.Automatic && !IsFarmSpot(s))
            .Where(s => s.MonsterDefinition is { ObjectKind: NpcObjectKind.Monster, IsActive: true } monster
                        && !bossNumbers.Contains(monster.Number)
                        && isIncluded(monster)
                        && monster.RespawnDelay <= TimeSpan.FromMinutes(1))
            .GroupBy(s => s.MonsterDefinition!)
            .OrderBy(g => GetLevel(g.Key))
            .ThenBy(g => g.Key.Number)
            .Select(g => (Monster: g.Key, Candidates: GetCandidates(terrain, g, safeX, safeY)))
            .Where(m => m.Candidates.Count > 0)
            .ToList();

        var spots = new List<Spot>();
        var placedOne = true;
        while (spots.Count < SpotsPerMap && placedOne)
        {
            placedOne = false;
            foreach (var (monster, candidates) in monsters)
            {
                if (spots.Count >= SpotsPerMap)
                {
                    break;
                }

                if (FindFarthestCandidate(candidates, spots, fixedSpots) is { } center)
                {
                    spots.Add(new Spot(monster, center.X, center.Y));
                    placedOne = true;
                }
            }
        }

        return spots;
    }

    /// <summary>
    /// Gets the possible spot centres in and next to the areas where the monster lives.
    /// </summary>
    private static List<(int X, int Y)> GetCandidates(GameMapTerrain terrain, IEnumerable<MonsterSpawnArea> areas, int safeX, int safeY)
    {
        var result = new HashSet<(int X, int Y)>();
        foreach (var area in areas)
        {
            var minX = Math.Max(Radius, Math.Min(area.X1, area.X2) - SearchMargin);
            var maxX = Math.Min(255 - Radius, Math.Max(area.X1, area.X2) + SearchMargin);
            var minY = Math.Max(Radius, Math.Min(area.Y1, area.Y2) - SearchMargin);
            var maxY = Math.Min(255 - Radius, Math.Max(area.Y1, area.Y2) + SearchMargin);
            for (var x = minX; x <= maxX; x++)
            {
                for (var y = minY; y <= maxY; y++)
                {
                    if (Distance(x, y, safeX, safeY) >= MinimumDistanceToSafezone
                        && CountFreeTiles(terrain, x, y) >= MinimumFreeTiles)
                    {
                        result.Add((x, y));
                    }
                }
            }
        }

        // Sorted, so that the result doesn't depend on the order of the hash set.
        return result.OrderBy(c => c.X).ThenBy(c => c.Y).ToList();
    }

    /// <summary>
    /// Gets the candidate which is farthest from all other spots, so that the spots are spread over the whole area of the monster.
    /// </summary>
    private static (int X, int Y)? FindFarthestCandidate(List<(int X, int Y)> candidates, List<Spot> spots, IReadOnlyCollection<Spot> fixedSpots)
    {
        (int X, int Y)? best = null;
        var bestDistance = (double)MinimumDistanceBetweenSpots;
        var otherSpots = spots.Concat(fixedSpots).ToList();
        foreach (var candidate in candidates)
        {
            var nearest = otherSpots.Count == 0
                ? double.MaxValue
                : otherSpots.Min(s => Distance(candidate.X, candidate.Y, s.X, s.Y));
            if (nearest > bestDistance || (best is null && nearest >= bestDistance))
            {
                bestDistance = nearest;
                best = candidate;
            }
        }

        return best;
    }

    private static int CountFreeTiles(GameMapTerrain terrain, int centerX, int centerY)
    {
        var count = 0;
        for (var x = centerX - Radius; x <= centerX + Radius; x++)
        {
            for (var y = centerY - Radius; y <= centerY + Radius; y++)
            {
                if (terrain.WalkMap[x, y] && !terrain.SafezoneMap[x, y])
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static void ApplySpawn(IContext context, GameMapDefinition map, short number, Spot spot)
    {
        var id = GetSpawnId(map.Number, number);
        var spawn = map.MonsterSpawns.FirstOrDefault(s => s.GetId() == id);
        if (spawn is null)
        {
            spawn = context.CreateNew<MonsterSpawnArea>();
            spawn.SetGuid(id);
            map.MonsterSpawns.Add(spawn);
        }

        spawn.GameMap = map;
        spawn.MonsterDefinition = spot.Monster;
        spawn.Quantity = MonstersPerSpot;
        spawn.Direction = Direction.Undefined;
        spawn.SpawnTrigger = SpawnTrigger.Automatic;
        spawn.WaveNumber = 0;
        spawn.X1 = (byte)(spot.X - Radius);
        spawn.X2 = (byte)(spot.X + Radius);
        spawn.Y1 = (byte)(spot.Y - Radius);
        spawn.Y2 = (byte)(spot.Y + Radius);
    }

    private static float GetLevel(MonsterDefinition monster)
        => monster.Attributes.FirstOrDefault(a => a.AttributeDefinition?.Id == Stats.Level.Id)?.Value ?? 0;

    private static double Distance(double x1, double y1, double x2, double y2) => Math.Sqrt(((x1 - x2) * (x1 - x2)) + ((y1 - y2) * (y1 - y2)));

    /// <summary>
    /// A farm spot which was chosen by hand.
    /// </summary>
    /// <param name="MapNumber">The map number.</param>
    /// <param name="MonsterNumber">The number of the monster.</param>
    /// <param name="X">The x coordinate of the centre.</param>
    /// <param name="Y">The y coordinate of the centre.</param>
    public sealed record FixedSpot(short MapNumber, short MonsterNumber, byte X, byte Y);

    private sealed record Spot(MonsterDefinition Monster, int X, int Y);
}
