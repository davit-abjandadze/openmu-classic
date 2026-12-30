// <copyright file="ClassicAida.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;

/// <summary>
/// Opens the map Aida on the classic server as an additional hunting map for high levels:
/// <list type="bullet">
///   <item>The red monsters of its second part rarely drop an excellent piece of one of the <see cref="HighSetNumbers">high sets</see>,
///     which otherwise only come from the Boxes of Kundun +4 and +5, see <see cref="ClassicAida2"/>. The monsters of the first part don't drop them.</item>
///   <item>It gets farm spots like the other maps, see <see cref="ClassicFarmSpots"/>, and the same NPCs, see <see cref="ClassicMapNpcs"/>.</item>
///   <item>One of the three Hell Maine of the original data spawns there, additionally to the one in the Arena. It has the same
///     strength, drops, respawn delay and hit limit, see <see cref="ClassicBosses"/>, and stands in a PvP spot like every boss.</item>
///   <item>The NPCs Osbourne and Jerridon don't stand there, because the classic server has no Jewel of Harmony.
///     Osbourne would turn excellent items into refining stones, which nobody can use.</item>
///   <item>The second part of the map is opened by <see cref="ClassicAida2"/>. Without it, its warp isn't offered, because its Season 5 monsters aren't active, so it's empty.</item>
/// </list>
/// </summary>
public static class ClassicAida
{
    /// <summary>
    /// The number of the map.
    /// </summary>
    public const byte MapNumber = 33;

    /// <summary>
    /// The chance that a monster of Aida 2 drops an excellent piece of a high set (0.01 %, one of 10,000 monsters).
    /// </summary>
    public const double HighSetDropChance = 0.0001;

    /// <summary>
    /// The numbers of the high sets: Storm Crow, Black Dragon, Dark Phoenix, Grand Soul, Divine, Thunder Hawk,
    /// Great Dragon, Dark Soul, Hurricane and Red Spirit.
    /// </summary>
    public static readonly IReadOnlyList<short> HighSetNumbers = [15, 16, 17, 18, 19, 20, 21, 22, 23, 24];

    /// <summary>
    /// The item groups of the set pieces: helms, armors, pants, gloves and boots.
    /// </summary>
    private static readonly IReadOnlyList<byte> SetItemGroups = [7, 8, 9, 10, 11];

    /// <summary>
    /// The numbers of the monsters of the first part of the map, which don't drop the high sets:
    /// Witch Queen, Blue Golem, Death Rider, Forest Orc and Death Tree.
    /// </summary>
    private static readonly IReadOnlyList<short> FirstPartMonsterNumbers = [304, 305, 306, 307, 308];

    /// <summary>
    /// The numbers of the NPCs of the original data which don't belong into Aida on the classic server: Osbourne and Jerridon.
    /// </summary>
    private static readonly IReadOnlyList<short> RemovedNpcNumbers = [369, 370];

    /// <summary>
    /// The description of the drop group of the high sets.
    /// </summary>
    private const string HighSetDropDescription = "Aida 2: excellent high sets (0.01% drop chance)";

    /// <summary>
    /// The number of Hell Maine.
    /// </summary>
    private const short HellMaineNumber = 309;

    /// <summary>
    /// The number of the original spawn of Hell Maine which is kept (108/147). It's the only one of the three which is
    /// far enough from the farm spots, so that the boss doesn't see the players who hunt there.
    /// </summary>
    private const short HellMaineSpawnNumber = 500;

    /// <summary>
    /// The position of the spawn of Hell Maine.
    /// </summary>
    private static readonly (byte X, byte Y) HellMainePosition = (108, 147);

    /// <summary>
    /// Opens the map. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <remarks>
    /// The farm spots and the NPCs are not part of it, see <see cref="ClassicFarmSpots"/> and <see cref="ClassicMapNpcs"/>.
    /// </remarks>
    public static async ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (gameConfiguration.Maps.FirstOrDefault(m => m.Number == MapNumber && m.Discriminator == 0) is not { } map)
        {
            return;
        }

        map.IsActive = true;
        var hellMaineSpawnId = GuidHelper.CreateGuid<MonsterSpawnArea>(MapNumber, HellMaineSpawnNumber);
        foreach (var spawn in map.MonsterSpawns
                     .Where(s => s.MonsterDefinition is { } monster
                                 && (RemovedNpcNumbers.Contains(monster.Number) || (monster.Number == HellMaineNumber && s.GetId() != hellMaineSpawnId)))
                     .ToList())
        {
            map.MonsterSpawns.Remove(spawn);
            await context.DeleteAsync(spawn).ConfigureAwait(false);
        }

        foreach (var warp in gameConfiguration.WarpList.Where(w => w.Gate?.Map == map && !w.Gate.IsSpawnGate))
        {
            warp.IsWarpable = false;
        }

        ApplyHighSetDrop(context, gameConfiguration);
    }

    /// <summary>
    /// Adds the spawn of Hell Maine again, if it was removed from the map. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <remarks>
    /// The spawn has the identifier of the original one, so a saved respawn time of the killed boss still applies to it.
    /// </remarks>
    public static void RestoreHellMaine(IContext context, GameConfiguration gameConfiguration)
    {
        if (gameConfiguration.Maps.FirstOrDefault(m => m.Number == MapNumber && m.Discriminator == 0) is not { } map
            || gameConfiguration.Monsters.FirstOrDefault(m => m.Number == HellMaineNumber) is not { } hellMaine
            || map.MonsterSpawns.Any(s => s.MonsterDefinition == hellMaine))
        {
            return;
        }

        var spawn = context.CreateNew<MonsterSpawnArea>();
        spawn.SetGuid(MapNumber, HellMaineSpawnNumber);
        spawn.GameMap = map;
        spawn.MonsterDefinition = hellMaine;
        spawn.Quantity = 1;
        spawn.Direction = Direction.Undefined;
        spawn.SpawnTrigger = SpawnTrigger.Automatic;
        spawn.X1 = HellMainePosition.X;
        spawn.X2 = HellMainePosition.X;
        spawn.Y1 = HellMainePosition.Y;
        spawn.Y2 = HellMainePosition.Y;
        map.MonsterSpawns.Add(spawn);
    }

    /// <summary>
    /// Takes the drop of the high sets from the monsters of the first part of the map, so that only the red monsters of
    /// the second part drop them, see <see cref="ClassicAida2"/>. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void RemoveHighSetDropOfFirstPart(GameConfiguration gameConfiguration)
    {
        var id = GetHighSetDropGroupId();
        if (gameConfiguration.DropItemGroups.FirstOrDefault(g => g.GetId() == id) is not { } dropGroup)
        {
            return;
        }

        dropGroup.Description = HighSetDropDescription;
        foreach (var monster in gameConfiguration.Monsters.Where(m => FirstPartMonsterNumbers.Contains(m.Number) && m.DropItemGroups.Contains(dropGroup)))
        {
            monster.DropItemGroups.Remove(dropGroup);
        }
    }

    /// <summary>
    /// Lets all monsters of the map stand still without a target, see <see cref="ClassicMonsterMovement"/>.
    /// It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void ApplyMoveRange(GameConfiguration gameConfiguration)
    {
        var monsters = gameConfiguration.Maps
            .Where(m => m.Number == MapNumber)
            .SelectMany(m => m.MonsterSpawns)
            .Select(s => s.MonsterDefinition)
            .OfType<MonsterDefinition>()
            .Where(m => m.ObjectKind == NpcObjectKind.Monster)
            .Distinct();
        foreach (var monster in monsters)
        {
            monster.MoveRange = Math.Min(monster.MoveRange, ClassicMonsterMovement.MaximumMoveRange);
        }
    }

    /// <summary>
    /// Gets the identifier of the drop group of the high sets.
    /// </summary>
    /// <returns>The identifier.</returns>
    internal static Guid GetHighSetDropGroupId() => GuidHelper.CreateGuid<DropItemGroup>(MapNumber, 255, 0);

    private static void ApplyHighSetDrop(IContext context, GameConfiguration gameConfiguration)
    {
        var id = GetHighSetDropGroupId();
        var dropGroup = gameConfiguration.DropItemGroups.FirstOrDefault(g => g.GetId() == id);
        if (dropGroup is null)
        {
            dropGroup = context.CreateNew<DropItemGroup>();
            dropGroup.SetGuid(id);
            gameConfiguration.DropItemGroups.Add(dropGroup);
        }

        dropGroup.Description = HighSetDropDescription;
        dropGroup.Chance = HighSetDropChance;
        dropGroup.ItemType = SpecialItemType.Excellent;
        foreach (var item in gameConfiguration.Items.Where(i => i.IsActive
                     && SetItemGroups.Contains(i.Group)
                     && HighSetNumbers.Contains(i.Number)
                     && !dropGroup.PossibleItems.Contains(i)))
        {
            dropGroup.PossibleItems.Add(item);
        }

        // It's a group of the monsters instead of the map: from a group of a map, a monster only drops items up to its own level.
        // The best pieces, e.g. the whole Hurricane set, are above the drop level of the strongest monster and would never drop.
        // The monsters of the second part get it when that part is opened, see ClassicAida2.
        RemoveHighSetDropOfFirstPart(gameConfiguration);
    }
}
