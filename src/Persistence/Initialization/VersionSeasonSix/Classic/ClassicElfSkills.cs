// <copyright file="ClassicElfSkills.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence.Initialization.CharacterClasses;
using MUnique.OpenMU.Persistence.Initialization.Skills;

/// <summary>
/// Activates the Crystal of Multi-Shot of the Muse Elf, which was introduced after Season 1.
/// <see cref="ClassicMerchantStores"/> puts it into the store of Elf Lala, like the other orbs of the Elf.
/// Like all skill learning items of the classic data, it has no character level requirement
/// (see <see cref="ClassicContentRestriction"/>).
/// </summary>
public static class ClassicElfSkills
{
    /// <summary>
    /// Scales Multi-Shot against players because a distant opponent is normally covered by only one projectile.
    /// </summary>
    internal const float MultiShotPvpMultiplier = 1.95f;

    /// <summary>
    /// With a sixth projectile the two center lanes overlap on a distant player. Both hits together
    /// should deal about the same damage as the single center hit of a five-projectile bow.
    /// </summary>
    internal const float MultiShotExtraProjectileFactor = 0.5f;

    /// <summary>
    /// Ice Arrow already has a range and freeze advantage against players.
    /// </summary>
    internal const float IceArrowPvpMultiplier = 1.55f;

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
    /// Adjusts Multi-Shot and Ice Arrow independently. Each PvM override keeps the original
    /// character multiplier against monsters, even when several projectiles hit.
    /// </summary>
    /// <param name="context">The persistence context.</param>
    /// <param name="gameConfiguration">The classic configuration.</param>
    public static void ApplyPvpBalance(IContext context, GameConfiguration gameConfiguration)
    {
        SetMultipliers(SkillNumber.MultiShot, MultiShotPvpMultiplier, 1f);
        SetMultipliers(SkillNumber.IceArrow, IceArrowPvpMultiplier, 2f);

        void SetMultipliers(SkillNumber number, float pvp, float pvm)
        {
            if (gameConfiguration.Skills.FirstOrDefault(s => s.Number == (short)number) is { } skill)
            {
                SetMultiplier(skill, Stats.SkillFinalMultiplier, pvp);
                SetMultiplier(skill, Stats.SkillFinalMultiplierPvm, pvm);
                if (number == SkillNumber.MultiShot)
                {
                    // The exponent is zero for regular bows, so their factor stays at one.
                    SetMultiplier(skill, Stats.SkillFinalMultiplier, MultiShotExtraProjectileFactor, Stats.ExtraProjectiles, InputOperator.ExponentiateByAttribute, AggregateType.Multiplicate);
                }
            }
        }

        void SetMultiplier(Skill skill, AttributeDefinition target, float factor, AttributeDefinition? input = null, InputOperator operation = InputOperator.Multiply, AggregateType aggregate = AggregateType.AddRaw)
        {
            input ??= Stats.SkillMultiplier;
            var existing = skill.AttributeRelationships.FirstOrDefault(r => r.TargetAttribute == target && r.InputAttribute == input);
            if (existing is null)
            {
                skill.AttributeRelationships.Add(CharacterClassHelper.CreateAttributeRelationship(context, gameConfiguration, target, factor, input, operation, aggregate));
            }
            else
            {
                existing.InputOperand = factor;
                existing.InputOperator = operation;
                existing.AggregateType = aggregate;
            }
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
