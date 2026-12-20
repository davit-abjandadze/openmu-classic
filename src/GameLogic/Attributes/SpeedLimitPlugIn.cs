// <copyright file="SpeedLimitPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Attributes;

using System.Runtime.InteropServices;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Limits the attack and magic speed per character class, instead of the one limit of the attribute definitions.
/// The limit of the attribute definitions has to be at least the highest limit of the classes.
/// A changed configuration applies when a character enters the game.
/// </summary>
[PlugIn]
[Display(Name = nameof(PlugInResources.SpeedLimitPlugIn_Name), Description = nameof(PlugInResources.SpeedLimitPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("B3E0C6A4-5F27-4D1B-8A93-2E6F1C7D4B58")]
public class SpeedLimitPlugIn : IFeaturePlugIn, ISupportCustomConfiguration<SpeedLimitConfiguration>, IDisabledByDefault
{
    /// <inheritdoc />
    public SpeedLimitConfiguration? Configuration { get; set; }

    /// <summary>
    /// Gets the speed of the equipped gloves.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The speed of the gloves, or 0 if the player has no gloves or they are broken.</returns>
    public static float GetGloveSpeed(Player player)
    {
        if (player.Inventory?.GetItem(InventoryConstants.GlovesSlot) is not { Definition: { } definition, Durability: > 0 })
        {
            return 0;
        }

        return definition.BasePowerUpAttributes
            .Where(powerUp => powerUp.TargetAttribute == Stats.AttackSpeedAny)
            .Sum(powerUp => powerUp.BaseValue);
    }

    /// <summary>
    /// Gets the speed of the active magic effects, like the Ale.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The speed of the magic effects.</returns>
    public static float GetEffectSpeed(Player player)
    {
        return player.MagicEffectList.GetActiveEffectsSnapshot()
            .SelectMany(effect => effect.PowerUpElements)
            .Where(powerUp => powerUp.Target == Stats.AttackSpeedAny && powerUp.Element.AggregateType == AggregateType.AddRaw)
            .Sum(powerUp => powerUp.Element.Value);
    }

    /// <summary>
    /// Adds the limits of the class of the selected character to the attributes of the player.
    /// </summary>
    /// <param name="player">The player, whose attributes were just created.</param>
    public void AddLimits(Player player)
    {
        if (this.Configuration is not { } configuration
            || player.Attributes is not { } attributes
            || player.SelectedCharacter?.CharacterClass is not { } characterClass)
        {
            return;
        }

        foreach (var entry in configuration.Entries.Where(entry => entry.CharacterClass == characterClass.Number))
        {
            _ = new SpeedLimitElement(attributes, configuration, entry, () => GetGloveSpeed(player), () => GetEffectSpeed(player));
        }
    }
}
