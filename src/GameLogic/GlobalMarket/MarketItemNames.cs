// <copyright file="MarketItemNames.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

using System.Globalization;
using MUnique.OpenMU.DataModel.Configuration.Items;

/// <summary>
/// The names of the items as the game client shows them. Some items are another one at each level, e.g. a
/// Box of Luck, which the configuration doesn't tell.
/// </summary>
internal static class MarketItemNames
{
    private static readonly Dictionary<(byte Group, short Number), string[]> NamesByLevel = new()
    {
        [(12, 11)] = ["Summon Goblin Jewel", "Summon Stone Golem Jewel", "Summon Assassin Jewel", "Summon Elite Yeti Jewel", "Summon Dark Knight Jewel", "Summon Bali Jewel", "Summon Soldier Jewel"],
        [(12, 30)] = ["Bundle of Jewel of Bless x10", "Bundle of Jewel of Bless x20", "Bundle of Jewel of Bless x30"],
        [(12, 31)] = ["Bundle of Jewel of Soul x10", "Bundle of Jewel of Soul x20", "Bundle of Jewel of Soul x30"],
        [(12, 141)] = ["Bundle of Jewel of Chaos x10", "Bundle of Jewel of Chaos x20", "Bundle of Jewel of Chaos x30"],
        [(13, 10)] = ["Budge Dragon Transformation Ring", "Giant Transformation Ring", "Skeleton Transformation Ring", "Poison Bull Fighter Transformation Ring", "Thunder Lich Transformation Ring", "Death Cow Transformation Ring"],
        [(13, 14)] = ["Loch's Feather", "Crest of Monarch"],
        [(13, 15)] = ["ENE Fruits", "VIT Fruits", "AGI Fruits", "STR Fruits"],
        [(14, 7)] = ["Potion of Bless", "Potion of Soul"],
        [(14, 11)] = ["Box of Luck", "Star of Sacred Birth", "Firecracker", "Heart of Love", "Olive of Love", "Silver Medal", "Gold Medal", "Box of Heaven", "Box of Kundun +1", "Box of Kundun +2", "Box of Kundun +3", "Box of Kundun +4", "Box of Kundun +5"],
        [(14, 21)] = ["Rena", "Stone", "Stone of Friendship", "Sign of Lord"],
    };

    /// <summary>
    /// Gets the name of an item at a level.
    /// </summary>
    /// <param name="definition">The definition of the item.</param>
    /// <param name="level">The level of the item.</param>
    /// <returns>The name, with the level unless it's a part of the name already.</returns>
    public static string GetName(ItemDefinition definition, byte level)
    {
        if (NamesByLevel.TryGetValue((definition.Group, definition.Number), out var names) && level < names.Length)
        {
            return names[level];
        }

        var name = definition.GetNameForLevel(level);
        return level > 0 ? string.Create(CultureInfo.InvariantCulture, $"{name} +{level}") : name;
    }
}
