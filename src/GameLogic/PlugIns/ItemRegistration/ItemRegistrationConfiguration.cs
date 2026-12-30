// <copyright file="ItemRegistrationConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ItemRegistration;

using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using MUnique.OpenMU.DataModel.Composition;

/// <summary>
/// Configuration for the item registration feature.
/// </summary>
public class ItemRegistrationConfiguration
{
    /// <summary>
    /// The number of the Golden Archer, which registers the Renas.
    /// </summary>
    public const short GoldenArcherNumber = 236;

    /// <summary>
    /// The number of registered Renas for which the Golden Archer gives a jewel.
    /// </summary>
    public const int RenasPerJewel = 10;

    /// <summary>
    /// Gets the jewels of the Golden Archer, of which one is chosen randomly: Bless, Soul and Chaos.
    /// </summary>
    public static IReadOnlyList<string> RenaJewels { get; } = ["14/13", "14/14", "12/15"];

    /// <summary>
    /// Gets or sets the list of item registration rules for NPCs.
    /// </summary>
    [Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.ItemRegistrationConfiguration_Rules_Name), Description = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.ItemRegistrationConfiguration_Rules_Description), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<NpcItemRegistrationRule> Rules { get; set; } = new List<NpcItemRegistrationRule>
    {
        new NpcItemRegistrationRule
        {
            NpcNumber = GoldenArcherNumber,
            AcceptedItemGroup = 14,
            AcceptedItemNumber = 21, // Rena
            RequiredItemsCount = 1,
            RewardZen = 5000000,

            ItemsPerBonus = RenasPerJewel,
            BonusItems = [.. RenaJewels],

            // No RewardDropItemGroup by default - select the DropItemGroup for Rena in the admin panel to enable item drops.
        },
    };
}
