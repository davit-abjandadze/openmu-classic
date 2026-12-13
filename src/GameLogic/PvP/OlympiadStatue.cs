// <copyright file="OlympiadStatue.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.Pathfinding;

/// <summary>A non-combat memorial for one promotion family on a Hero stage.</summary>
public sealed class OlympiadStatue : NonPlayerCharacter
{
    /// <summary>Stage centers in Lorencia, Devias and Tarkan, aligned with the client model.</summary>
    internal static readonly IReadOnlyDictionary<ushort, Point> Centers = new Dictionary<ushort, Point>
    {
        [0] = new(141, 128),
        [2] = new(208, 45),
        [8] = new(196, 60),
    };

    private OlympiadStatue(MonsterSpawnArea spawn, GameMap map, CharacterClass family, OlympiadOutfit outfit)
        : base(spawn, spawn.MonsterDefinition!, map)
    {
        this.Family = family;
        this.Outfit = outfit;
    }

    /// <summary>Gets the name shown above this display.</summary>
    public string HeroName => this.Outfit.Name;

    /// <summary>Gets the equipment and class to render on extended clients.</summary>
    public IAppearanceData Appearance => this.Outfit;

    /// <summary>Gets the current public snapshot.</summary>
    internal OlympiadOutfit Outfit { get; }

    /// <summary>Gets the class whose current title is displayed when the statue is selected.</summary>
    internal CharacterClass Family { get; }

    /// <summary>Places the four Classic families on the raised corners of the stage.</summary>
    /// <param name="map">Loaded map instance.</param>
    /// <param name="configuration">Active game data.</param>
    /// <param name="outfits">Confirmed title holders by promotion family.</param>
    internal static async ValueTask PlaceAsync(GameMap map, GameConfiguration configuration, IReadOnlyDictionary<byte, OlympiadOutfit> outfits)
    {
        if (!Centers.TryGetValue(map.MapId, out var center)
            || configuration.Monsters.FirstOrDefault(m => m.Number == IllusionTempleStoneStatueTalkPlugIn.StoneStatueNumber) is not { } model)
        {
            return;
        }

        Point Offset(int x, int y) => new((byte)(center.X + x), (byte)(center.Y + y));
        Point[] positions = [Offset(-2, -2), Offset(1, -2), Offset(-2, 1), Offset(1, 1)];
        if (map.MapId == 0)
        {
            positions = [.. positions, new(132, 119), new(137, 119), new(132, 135), new(137, 135)];
        }

        var families = configuration.CharacterClasses.Where(c => c.IsActive)
            .Select(OlympiadSeason.GetFamily)
            .DistinctBy(c => c.Number)
            .OrderBy(c => c.Number);
        foreach (var (family, position) in families.Zip(positions))
        {
            outfits.TryGetValue(family.Number, out var outfit);
            var existing = map.GetNpcsInRange(position, 1).FirstOrDefault(n => n.Position == position);
            if (existing is OlympiadStatue previous)
            {
                if (outfit is not null && previous.Outfit.Matches(outfit))
                {
                    continue;
                }

                await map.RemoveAsync(previous).ConfigureAwait(false);
                await previous.DisposeAsync().ConfigureAwait(false);
            }

            // The former fountain tiles carry both Safezone and Blocked. Leave their collision flags intact.
            var tile = (TerrainAttributeType)map.Terrain.AttributeMap[position.X, position.Y];
            if (outfit is null || (!map.Terrain.SafezoneMap[position.X, position.Y] && tile != (TerrainAttributeType.Safezone | TerrainAttributeType.Blocked))
                || existing is not null and not OlympiadStatue)
            {
                continue;
            }

            var area = new MonsterSpawnArea
            {
                MonsterDefinition = model,
                Quantity = 1,
                X1 = position.X,
                X2 = position.X,
                Y1 = position.Y,
                Y2 = position.Y,
                Direction = position.X < center.X ? Direction.SouthEast : Direction.South,
            };
            var statue = new OlympiadStatue(area, map, family, outfit);
            statue.Initialize();
            await map.AddAsync(statue).ConfigureAwait(false);
        }
    }
}
