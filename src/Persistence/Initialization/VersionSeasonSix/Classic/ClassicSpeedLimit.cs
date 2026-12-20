// <copyright file="ClassicSpeedLimit.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence.Initialization.CharacterClasses;
using MUnique.OpenMU.Persistence.Initialization.Skills;

/// <summary>
/// The speed limits of the classic server. With the one limit of 200, the standard builds reached it at 1 to 7 resets,
/// and the items and the agility added no speed afterwards. The classes get their own limits now, so that the
/// speed adds about 15 % damage per second for each class at the most. The values were found with a static
/// calculation of all classic weapons, gloves and options, and with a simulation of duels between optimized characters
/// of all classes with the damage calculation of the server (~134,000 duels, 0 to 55 resets, +9 to +13 gear).
/// <list type="bullet">
///   <item>The speed by agility counts fully up to 200 minus the speed of the slowest top weapon and the best gloves
///         (159 for the attack speed, 169 for the magic speed). Above it, it slows down and stops at a value which the
///         standard build reaches at 55 resets. So the weapon, the gloves and the options always add speed, even at 55 resets.</item>
///   <item>The staffs are slower and closer to each other than the weapons of the Knight and the Elf, so the speed options
///         add half more magic speed, and the Ale adds 30 % more magic speed.</item>
///   <item>The best weapon of the Knight is the slowest (Knight Blade 35, against bows of 45), so his agility speed may
///         reach 6 more; the Elf's 5 less.</item>
///   <item>The new limits open between 10 and 15 resets. Up to 10 resets, the speed stays limited to 200, and only
///         the Ale adds speed above it, so the duels of the low resets stay as they are.</item>
///   <item>The Ale adds 10 instead of 20. With 20, it outweighed two excellent speed options, and the classes which
///         had already reached 200 at low resets (the wizards) didn't profit from it.</item>
///   <item>Above the opening, the agility speed grew by only 0 to 9 until 55 resets, so the characters seemed to stand still.
///         Each class gets a speed bonus by resets, which grows linearly from 15 to 55 resets and raises its limit by the
///         same amount: the Knight 26, the Elf and the strength Magic Gladiator 20, the wizard and the energy Magic Gladiator 14.
///         The raised limit opens the capped options and Ale of the wizards, too, so they need less; with the same bonus for
///         all classes, the Knight fell behind and the wizard got ahead.</item>
/// </list>
/// In the duel simulation, the spread between the best and the worst class stayed within the noise without the Ale
/// (10.7 against 8.4 to 8.6 of two runs of the old limit), and with the Ale at 11.4 (old limit with an Ale of 10: 12.0, of 20: 16.3).
/// The duels at high resets got about 5 % shorter. With the reset bonus, the spread stayed the same (11.7 against 11.3, two runs of
/// the old limit 9.8 and 10.9), and the duels at 55 resets got about 9 % shorter than with the old limit.
/// </summary>
public static class ClassicSpeedLimit
{
    /// <summary>
    /// The speed which the Ale adds. The Season 6 data gives 20.
    /// </summary>
    internal const float AleAttackSpeed = 10;

    /// <summary>
    /// The limit up to <see cref="OpeningStartResets"/>, as in the Season 6 data.
    /// </summary>
    internal const float PreviousLimit = 200;

    /// <summary>
    /// The reset count up to which the <see cref="PreviousLimit"/> applies.
    /// </summary>
    internal const int OpeningStartResets = 10;

    /// <summary>
    /// The reset count from which the limits of the classes apply fully.
    /// </summary>
    internal const int OpeningEndResets = 15;

    /// <summary>
    /// The reset count from which the reset bonus of the classes grows.
    /// </summary>
    internal const int ResetBonusStartResets = 15;

    /// <summary>
    /// The reset count at which the classes have their full reset bonus.
    /// </summary>
    internal const int ResetBonusEndResets = 55;

    /// <summary>
    /// The factor of the magic speed of the item options for the wizard and the energy Magic Gladiator.
    /// </summary>
    internal const float MagicOptionFactor = 1.5f;

    /// <summary>
    /// The factor of the magic speed of the Ale for the wizard and the energy Magic Gladiator.
    /// </summary>
    internal const float MagicEffectFactor = 1.3f;

    private static readonly CharacterClassNumber[] WizardClasses = [CharacterClassNumber.DarkWizard, CharacterClassNumber.SoulMaster, CharacterClassNumber.GrandMaster];

    private static readonly CharacterClassNumber[] KnightClasses = [CharacterClassNumber.DarkKnight, CharacterClassNumber.BladeKnight, CharacterClassNumber.BladeMaster];

    private static readonly CharacterClassNumber[] ElfClasses = [CharacterClassNumber.FairyElf, CharacterClassNumber.MuseElf, CharacterClassNumber.HighElf];

    private static readonly CharacterClassNumber[] MagicGladiatorClasses = [CharacterClassNumber.MagicGladiator, CharacterClassNumber.DuelMaster];

    /// <summary>
    /// Gets the highest limit of all classes with their full reset bonus, which is the limit of the attribute definitions.
    /// </summary>
    internal static float Maximum => CreateConfiguration().Entries.Max(entry => entry.Maximum + entry.ResetBonus);

    /// <summary>
    /// Creates the configuration of the <see cref="SpeedLimitPlugIn"/>.
    /// </summary>
    /// <returns>The configuration.</returns>
    public static SpeedLimitConfiguration CreateConfiguration()
    {
        var configuration = new SpeedLimitConfiguration
        {
            PreviousLimit = PreviousLimit,
            OpeningStartResets = OpeningStartResets,
            OpeningEndResets = OpeningEndResets,
            ResetBonusStartResets = ResetBonusStartResets,
            ResetBonusEndResets = ResetBonusEndResets,
        };

        // The agility speed factors let the standard build reach the agility speed maximum at 55 resets
        // (agility speed of the Knight 660, the wizard 2098, the Elf 514, the Magic Gladiator 908 and 1542).
        var wizard = new Limit(252, 169, 177.75f, 0.004537f, MagicOptionFactor, MagicEffectFactor, 14);
        var knight = new Limit(240, 159, 170, 0.021956f, 1, 1, 26);
        var elf = new Limit(241, 159, 159.5f, 0.00141f, 1, 1, 20);
        var magicGladiatorAttack = new Limit(241, 159, 164.5f, 0.007339f, 1, 1, 20);
        var magicGladiatorMagic = new Limit(251, 169, 177.25f, 0.00601f, MagicOptionFactor, MagicEffectFactor, 14);

        // The wizard's attack speed got the parameters of his magic speed in the simulation, too; it only matters for his normal attack.
        Add(configuration, WizardClasses, SpeedLimitTarget.AttackSpeed, wizard);
        Add(configuration, WizardClasses, SpeedLimitTarget.MagicSpeed, wizard);
        Add(configuration, KnightClasses, SpeedLimitTarget.AttackSpeed, knight);
        Add(configuration, KnightClasses, SpeedLimitTarget.MagicSpeed, knight);
        Add(configuration, ElfClasses, SpeedLimitTarget.AttackSpeed, elf);
        Add(configuration, ElfClasses, SpeedLimitTarget.MagicSpeed, elf);
        Add(configuration, MagicGladiatorClasses, SpeedLimitTarget.AttackSpeed, magicGladiatorAttack);
        Add(configuration, MagicGladiatorClasses, SpeedLimitTarget.MagicSpeed, magicGladiatorMagic);
        return configuration;
    }

    /// <summary>
    /// Raises the limit of the attack and magic speed definitions to the highest limit of the classes with their reset bonus, and sets the speed of the Ale.
    /// Applying it again changes nothing.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(GameConfiguration gameConfiguration)
    {
        Stats.AttackSpeed.GetPersistent(gameConfiguration).MaximumValue = Maximum;
        Stats.MagicSpeed.GetPersistent(gameConfiguration).MaximumValue = Maximum;
        foreach (var powerUp in gameConfiguration.MagicEffects
                     .Where(effect => effect.Number == (short)MagicEffectNumber.Alcohol)
                     .SelectMany(effect => effect.PowerUpDefinitions)
                     .Where(powerUp => powerUp.TargetAttribute?.Id == Stats.AttackSpeedAny.Id && powerUp.Boost is not null))
        {
            powerUp.Boost!.ConstantValue.Value = AleAttackSpeed;
        }
    }

    private static void Add(SpeedLimitConfiguration configuration, CharacterClassNumber[] classes, SpeedLimitTarget speed, Limit limit)
    {
        foreach (var characterClass in classes)
        {
            configuration.Entries.Add(new SpeedLimitEntry
            {
                CharacterClass = (byte)characterClass,
                Speed = speed,
                Maximum = limit.Maximum,
                FullAgilitySpeed = limit.FullAgilitySpeed,
                AgilitySpeedMaximum = limit.AgilitySpeedMaximum,
                AgilitySpeedFactor = limit.AgilitySpeedFactor,
                OptionFactor = limit.OptionFactor,
                EffectFactor = limit.EffectFactor,
                ResetBonus = limit.ResetBonus,
            });
        }
    }

    private readonly record struct Limit(float Maximum, float FullAgilitySpeed, float AgilitySpeedMaximum, float AgilitySpeedFactor, float OptionFactor, float EffectFactor, float ResetBonus);
}
