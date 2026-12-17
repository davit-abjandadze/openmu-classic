// <copyright file="ClassicElfSkills.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;

/// <summary>
/// Activates the Crystal of Multi-Shot of the Muse Elf, which was introduced after Season 1.
/// <see cref="ClassicMerchantStores"/> puts it into the store of Elf Lala, like the other orbs of the Elf.
/// Like all skill learning items of the classic data, it has no character level requirement
/// (see <see cref="ClassicContentRestriction"/>).
/// </summary>
/// <remarks>
/// The duel simulation showed that Multi-Shot keeps the classes balanced in PvP, it only makes the Elf a bit
/// stronger around 10 resets, which <see cref="ClassicPvpClassBalance"/> takes into account.
/// </remarks>
public static class ClassicElfSkills
{
    /// <summary>
    /// The item group of the Crystal of Multi-Shot.
    /// </summary>
    internal const byte CrystalOfMultiShotGroup = 12;

    /// <summary>
    /// The item number of the Crystal of Multi-Shot.
    /// </summary>
    internal const short CrystalOfMultiShotNumber = 45;

    /// <summary>
    /// Activates the skill learning items. Applying it again changes nothing.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(GameConfiguration gameConfiguration)
    {
        foreach (var item in gameConfiguration.Items.Where(IsElfSkillItem))
        {
            item.IsActive = true;
        }
    }

    /// <summary>
    /// Determines whether the item is one of the activated skill learning items.
    /// </summary>
    /// <param name="item">The item definition.</param>
    /// <returns><c>true</c>, if it's the Crystal of Multi-Shot.</returns>
    internal static bool IsElfSkillItem(ItemDefinition item)
        => item.Group == CrystalOfMultiShotGroup && item.Number == CrystalOfMultiShotNumber;
}
