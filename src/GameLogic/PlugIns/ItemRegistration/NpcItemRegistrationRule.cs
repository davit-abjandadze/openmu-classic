// <copyright file="NpcItemRegistrationRule.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ItemRegistration;

using System.ComponentModel.DataAnnotations;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;

/// <summary>
/// Rule defining item registration settings for a specific NPC.
/// </summary>
public class NpcItemRegistrationRule
{
    /// <summary>
    /// Gets or sets the NPC definition number.
    /// </summary>
    /// <remarks>
    /// Defaults to 0 (an invalid, unassigned NPC number) rather than an existing NPC's number.
    /// Otherwise, a freshly-added rule would look like a valid duplicate of that NPC's rule
    /// until an admin edits it, and <c>Rules.FirstOrDefault(r => r.NpcNumber == npcNumber)</c>
    /// lookups could silently pick the wrong one of the two.
    /// </remarks>
    [Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_NpcNumber_Name), Description = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_NpcNumber_Description), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
    [Range(1, short.MaxValue, ErrorMessage = "Please set a valid NPC number.")]
    public short NpcNumber { get; set; }

    /// <summary>
    /// Gets or sets the item group of the accepted item.
    /// </summary>
    [Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_AcceptedItemGroup_Name), Description = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_AcceptedItemGroup_Description), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
    [Range(0, 15, ErrorMessage = "Please set a valid item group.")]
    public byte AcceptedItemGroup { get; set; }

    /// <summary>
    /// Gets or sets the item number of the accepted item.
    /// </summary>
    [Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_AcceptedItemNumber_Name), Description = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_AcceptedItemNumber_Description), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
    [Range(0, short.MaxValue, ErrorMessage = "Please set a valid item number.")]
    public short AcceptedItemNumber { get; set; }

    /// <summary>
    /// Gets or sets the item level of the accepted item. Items of other levels are not touched, e.g. the Sign of Lord is a Rena of level 3.
    /// </summary>
    [Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_AcceptedItemLevel_Name), Description = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_AcceptedItemLevel_Description), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
    [Range(0, 15, ErrorMessage = "Please set a valid item level.")]
    public byte AcceptedItemLevel { get; set; }

    /// <summary>
    /// Gets or sets the number of items required to register to receive a reward. Default is 1.
    /// </summary>
    [Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_RequiredItemsCount_Name), Description = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_RequiredItemsCount_Description), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
    [Range(1, int.MaxValue, ErrorMessage = "At least 1 item must be required.")]
    public int RequiredItemsCount { get; set; } = 1;

    /// <summary>
    /// Gets or sets the Zen reward amount when the required count is reached.
    /// </summary>
    [Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_RewardZen_Name), Description = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_RewardZen_Description), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
    [Range(0, int.MaxValue, ErrorMessage = "Reward Zen can't be negative.")]
    public int RewardZen { get; set; }

    /// <summary>
    /// Gets or sets the <see cref="DropItemGroup"/> used to generate the item reward drop.
    /// </summary>
    [Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_RewardDropItemGroup_Name), Description = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_RewardDropItemGroup_Description), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
    public virtual DropItemGroup? RewardDropItemGroup { get; set; }

    /// <summary>
    /// Gets or sets the number of registered items for which the player gets one of the <see cref="BonusItems"/>. With 0, there is no bonus.
    /// </summary>
    [Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_ItemsPerBonus_Name), Description = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_ItemsPerBonus_Description), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
    [Range(0, int.MaxValue, ErrorMessage = "The number of items per bonus can't be negative.")]
    public int ItemsPerBonus { get; set; }

    /// <summary>
    /// Gets or sets the bonus items, of which one is chosen randomly, as group/number of the item.
    /// </summary>
    [Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_BonusItems_Name), Description = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.NpcItemRegistrationRule_BonusItems_Description), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
    public IList<string> BonusItems { get; set; } = [];

    /// <summary>
    /// Determines whether the item can be registered. Equipped items and items of the personal store are not accepted.
    /// </summary>
    /// <param name="item">The item of an inventory.</param>
    /// <returns><c>true</c>, if the item can be registered; otherwise, <c>false</c>.</returns>
    public bool Accepts(Item item)
        => item.Definition is { } definition
           && definition.Group == this.AcceptedItemGroup
           && definition.Number == this.AcceptedItemNumber
           && item.Level == this.AcceptedItemLevel
           && item.ItemSlot > InventoryConstants.LastEquippableItemSlotIndex
           && item.ItemSlot < InventoryConstants.FirstStoreItemSlotIndex;

    /// <summary>
    /// Gets the definitions of the <see cref="BonusItems"/>. Unknown and inactive items are left out.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <returns>The definitions of the bonus items.</returns>
    public IEnumerable<ItemDefinition> GetBonusItemDefinitions(GameConfiguration gameConfiguration)
    {
        foreach (var key in this.BonusItems)
        {
            var parts = key.Split('/');
            if (parts.Length == 2
                && byte.TryParse(parts[0], out var group)
                && short.TryParse(parts[1], out var number)
                && gameConfiguration.Items.FirstOrDefault(i => i.Group == group && i.Number == number && i.IsActive) is { } definition)
            {
                yield return definition;
            }
        }
    }
}
