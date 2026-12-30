// <copyright file="ClassicSpeedLimit.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence.Initialization.CharacterClasses;
using MUnique.OpenMU.Persistence.Initialization.Skills;

/// <summary>
/// The speed limits of the classic server. The Season 6 data limits the whole speed to 200. A character with a lot of agility
/// reaches that without any items, so the speed of the items was lost.
/// <list type="bullet">
///   <item>Only the speed by agility is limited to 200, for all classes and at every reset count. The weapon, the gloves,
///         the item options and the Ale always add their full speed on top of it.</item>
///   <item>The staffs are slower and closer to each other than the weapons of the Knight and the Elf, so the speed options
///         add half more magic speed, and the Ale adds 30 % more magic speed. The factor of the options opens between 10 and 15 resets.</item>
///   <item>The Ale adds 10 instead of 20. With 20, it outweighed two excellent speed options.</item>
///   <item>Each class gets a speed bonus by resets, which grows linearly from 15 to 55 resets: the Knight 26, the Elf and the
///         strength Magic Gladiator 20, the wizard and the energy Magic Gladiator 14.</item>
/// </list>
/// </summary>
public static class ClassicSpeedLimit
{
    /// <summary>
    /// The speed which the Ale adds. The Season 6 data gives 20.
    /// </summary>
    internal const float AleAttackSpeed = 10;

    /// <summary>
    /// The limit of the speed by agility.
    /// </summary>
    internal const float AgilitySpeedLimit = 200;

    /// <summary>
    /// The highest speed without the reset bonus. It's only a safeguard: the fastest classic items and the Ale
    /// don't reach it on top of the <see cref="AgilitySpeedLimit"/>.
    /// </summary>
    internal const float SpeedMaximum = 320;

    /// <summary>
    /// The reset count from which the <see cref="MagicOptionFactor"/> starts to apply.
    /// </summary>
    internal const int OpeningStartResets = 10;

    /// <summary>
    /// The reset count from which the <see cref="MagicOptionFactor"/> applies fully.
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
            PreviousLimit = AgilitySpeedLimit,
            OpeningStartResets = OpeningStartResets,
            OpeningEndResets = OpeningEndResets,
            ResetBonusStartResets = ResetBonusStartResets,
            ResetBonusEndResets = ResetBonusEndResets,
        };

        var wizard = new Limit(MagicOptionFactor, MagicEffectFactor, 14);
        var knight = new Limit(1, 1, 26);
        var elf = new Limit(1, 1, 20);
        var magicGladiatorAttack = new Limit(1, 1, 20);
        var magicGladiatorMagic = new Limit(MagicOptionFactor, MagicEffectFactor, 14);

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
                Maximum = SpeedMaximum,
                FullAgilitySpeed = AgilitySpeedLimit,
                AgilitySpeedMaximum = AgilitySpeedLimit,
                OptionFactor = limit.OptionFactor,
                EffectFactor = limit.EffectFactor,
                ResetBonus = limit.ResetBonus,
            });
        }
    }

    private readonly record struct Limit(float OptionFactor, float EffectFactor, float ResetBonus);
}
