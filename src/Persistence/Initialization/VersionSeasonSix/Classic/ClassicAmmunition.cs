// <copyright file="ClassicAmmunition.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Attributes;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence.Initialization.Skills;

/// <summary>
/// Lets the bows and crossbows of the classic server shoot without arrows and bolts.
/// </summary>
/// <remarks>
/// In the original data, every hit of a bow or crossbow uses up one arrow or bolt, and without them the fairy elf
/// can't attack (see <see cref="Stats.AmmunitionConsumptionRate"/>). On the classic server, the elf doesn't need to
/// carry and refill ammunition, like the other classes which don't need any.
/// </remarks>
public static class ClassicAmmunition
{
    /// <summary>
    /// The item group of the bows and crossbows.
    /// </summary>
    private const byte BowsGroup = 4;

    /// <summary>
    /// The extra mana the client checks while Infinity Arrow is active.
    /// </summary>
    private const int InfinityArrowExtraMana = 10;

    /// <summary>
    /// Sets the ammunition consumption of all bows and crossbows to zero. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(GameConfiguration gameConfiguration)
    {
        foreach (var item in gameConfiguration.Items.Where(i => i.Group == BowsGroup))
        {
            foreach (var powerUp in item.BasePowerUpAttributes.Where(p => p.TargetAttribute == Stats.AmmunitionConsumptionRate))
            {
                powerUp.BaseValue = 0;
            }
        }
    }

    /// <summary>
    /// Assigns the Infinity Arrow surcharge to the buff. Classic bows always have
    /// zero ammunition consumption, so that rate cannot indicate an active buff.
    /// </summary>
    /// <param name="context">The persistence context.</param>
    /// <param name="gameConfiguration">The classic game configuration.</param>
    internal static void ApplyManaCost(IContext context, GameConfiguration gameConfiguration)
    {
        var manaCost = Stats.SkillExtraManaCost.GetPersistent(gameConfiguration);
        foreach (var ammunition in gameConfiguration.Items.Where(item => item.IsAmmunition))
        {
            foreach (var bonus in ammunition.BasePowerUpAttributes.Where(p => p.TargetAttribute == manaCost))
            {
                bonus.BonusPerLevelTable = null;
            }
        }

        var effect = gameConfiguration.MagicEffects.FirstOrDefault(e => e.Number == (byte)MagicEffectNumber.InfiniteArrow);
        if (effect is not null && effect.PowerUpDefinitions.All(p => p.TargetAttribute != manaCost))
        {
            var surcharge = context.CreateNew<PowerUpDefinition>();
            surcharge.TargetAttribute = manaCost;
            surcharge.Boost = context.CreateNew<PowerUpDefinitionValue>();
            surcharge.Boost.ConstantValue.Value = InfinityArrowExtraMana;
            surcharge.Boost.ConstantValue.AggregateType = AggregateType.AddRaw;
            effect.PowerUpDefinitions.Add(surcharge);
        }
    }
}
