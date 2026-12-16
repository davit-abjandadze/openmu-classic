// <copyright file="ClassicMagicGladiatorSkills.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;

/// <summary>
/// Activates the Crystal of Flame Strike and the Scroll of Gigantic Storm of the Magic Gladiator, which were
/// introduced after Season 1. <see cref="ClassicMerchantStores"/> puts them into the store of Hanzo the Blacksmith,
/// like the other orbs of the Magic Gladiator. Like all skill learning items of the classic data, they have
/// no character level requirement (see <see cref="ClassicContentRestriction"/>).
/// </summary>
public static class ClassicMagicGladiatorSkills
{
    /// <summary>
    /// The item group of the Crystal of Flame Strike.
    /// </summary>
    internal const byte CrystalOfFlameStrikeGroup = 12;

    /// <summary>
    /// The item number of the Crystal of Flame Strike.
    /// </summary>
    internal const short CrystalOfFlameStrikeNumber = 47;

    /// <summary>
    /// The item group of the Scroll of Gigantic Storm.
    /// </summary>
    internal const byte ScrollOfGiganticStormGroup = 15;

    /// <summary>
    /// The item number of the Scroll of Gigantic Storm.
    /// </summary>
    internal const short ScrollOfGiganticStormNumber = 29;

    /// <summary>
    /// Activates the skill learning items. Applying it again changes nothing.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(GameConfiguration gameConfiguration)
    {
        foreach (var item in gameConfiguration.Items.Where(IsMagicGladiatorSkillItem))
        {
            item.IsActive = true;
        }
    }

    /// <summary>
    /// Determines whether the item is one of the activated skill learning items.
    /// </summary>
    /// <param name="item">The item definition.</param>
    /// <returns><c>true</c>, if it's the Crystal of Flame Strike or the Scroll of Gigantic Storm.</returns>
    internal static bool IsMagicGladiatorSkillItem(ItemDefinition item)
        => (item.Group == CrystalOfFlameStrikeGroup && item.Number == CrystalOfFlameStrikeNumber)
           || (item.Group == ScrollOfGiganticStormGroup && item.Number == ScrollOfGiganticStormNumber);
}
