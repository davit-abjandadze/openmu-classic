// <copyright file="ClassicPvpClassBalance.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.Persistence.Initialization.CharacterClasses;
using MUnique.OpenMU.Persistence.Initialization.Skills;

/// <summary>
/// The damage factors of the <see cref="PvpClassBalancePlugIn"/> on the classic server, on top of the <see cref="ClassicClassBalance"/>.
/// </summary>
/// <remarks>
/// The stage is the level plus <see cref="LevelsPerReset"/> times the resets. The first three points retain the
/// original low-level calibration. From level 400 the factors target duels with excellent gear at every reset
/// from 0 through 55. The three equipment profiles cover exchange items with three options and two sets of
/// single-option equipment from the Boxes of Kundun. Each profile has equal weight. The exchange sets from +9 and
/// the Kundun +5 sets from +11 keep their own factors when they are upgraded up to +13, apart from each other.
/// The equipment factors are calibrated with both players in complete sets of the same level and source; in other
/// duels each attacker gets the factors of its own pieces, see <see cref="PvpClassBalancePlugIn"/>.
/// The Knight uses the weapon combo, the Wizard teleports away from melee attacks and the strength Gladiator
/// uses Flame Strike at 0 and 1 resets and Power Slash from then on. Flame Strike deals less damage to players, see
/// <see cref="ClassicMagicGladiatorSkills.FlameStrikePvpMultiplier"/>, so both skills are usable at low resets.
/// The Elf keeps a melee opponent at range and walks up to a caster, so her Multi-Shot hits with more arrows.
/// The wizardry factor covers the energy Gladiator separately. The Elf's two ranged skills
/// have independent PvP multipliers in <see cref="ClassicElfSkills"/> because Ice Arrow can also stop a pursuit.
/// The repeated arrows of one Multi-Shot on the same player are reduced by <see cref="MultiShotRepeatedHitFactors"/>,
/// the second hit of the Wizard's Evil Spirit by <see cref="EvilSpiritRepeatedHitFactors"/>.
/// The simulation uses healing and mana potions. In PvP, the healing potions recover as if the vitality were at most
/// <see cref="PotionVitalityShare"/> of the stat points, so a vitality build doesn't get both more health and more recovery.
/// A Knight with more vitality than this also takes more damage from players, see <see cref="KnightVitalityDamageExponent"/>.
/// A weapon weaker than the best excellent +13 weapon of the class deals less damage to players, see <see cref="WeaponFactorExponent"/>.
/// Directional adjustments compensate for range and skill
/// differences that a single class factor cannot cover, such as chasing a teleporting Wizard with a combo.
/// The last adjustment of each class comes from duels which also follow the timing of the game client: the length of the
/// animations, the hit shocks which interrupt them, the ping, and the reaction time and mistakes of the players. They need
/// the hit shock protection of <see cref="ClassicHitShock"/>. They don't aim at equal chances in every pairing.
/// Every pairing got its own adjustment afterwards, which does aim at equal chances: the duels behind it let both players choose
/// between several ways to play each class, and cover flawless, good and average players with the habits of the recorded fights.
/// </remarks>
public static class ClassicPvpClassBalance
{
    /// <summary>
    /// The levels which one reset counts as: a reset gives as many points (500) as 100 levels (5 per level).
    /// </summary>
    internal const int LevelsPerReset = 100;

    /// <summary>
    /// The highest share of the stat points which counts as vitality for the potions in PvP.
    /// The builds which the factors are calibrated with have at most 9 % vitality, so their potions recover as before.
    /// A vitality build keeps its health, but its potions don't recover more than with this share,
    /// otherwise a large healing potion (30 % of the maximum health every 0.5 seconds) makes it almost unbeatable.
    /// </summary>
    internal const float PotionVitalityShare = 0.09f;

    /// <summary>
    /// The <see cref="PvpVitalityDamage.Exponent"/> of the Knight.
    /// </summary>
    /// <remarks>
    /// Even with the limited potions, a Knight with 20 % vitality won 72 to 85 % of his duels up to 30 resets, against the
    /// Elf 90 to 98 %. With this value he wins 41 to 53 %, a little less than the usual build, and 33 % with 55 resets.
    /// </remarks>
    internal const float KnightVitalityDamageExponent = 0.4f;

    /// <summary>
    /// The seconds after the last attack of another player in which the <see cref="PotionVitalityShare"/> applies.
    /// </summary>
    internal const int PotionLimitSeconds = 10;

    /// <summary>
    /// The exponent of the weapon factor in PvP: a weapon with less damage than the reference of its class deals
    /// the damage times (weapon damage / reference) to the power of this value.
    /// </summary>
    /// <remarks>
    /// Without it, the stats outgrow the weapon: at 55 resets an Elf with the excellent Arrow Viper Bow +13 won only 57 %
    /// of the duels against an Elf with the excellent Chaos Nature Bow +13 (96 % at reset 1), although the bow does 31 % less damage.
    /// With this exponent, the Chaos Nature Bow deals 11 % less damage to players, and the Viper wins 72 to 79 % from reset 15 on.
    /// An exponent of 0.5 made the better bow win 85 to 99 %, so that a weapon decided the duel alone.
    /// The best weapons of the other classes differ by less than a few percent from the ones below them, so it hardly changes them.
    /// The references are the best weapons, so the duels in complete sets of the factors stay as they are.
    /// </remarks>
    internal const float WeaponFactorExponent = 0.3f;

    /// <summary>
    /// The stage from which on the <see cref="WeaponFactorExponent"/> grows: 7 resets at level 400.
    /// Below it, the weapon already matters, because the stats are low.
    /// </summary>
    internal const int WeaponFactorStartStage = 1100;

    /// <summary>
    /// The stage from which on the full <see cref="WeaponFactorExponent"/> applies: 15 resets at level 400.
    /// </summary>
    internal const int WeaponFactorFullStage = 1900;

    /// <summary>
    /// The average physical damage of an excellent Knight Blade +13 (180 to 188), the Knight's weapon in the calibrated sets.
    /// </summary>
    /// <remarks>
    /// Some two-handed weapons, like the Dark Breaker, deal more. They keep the full damage, like every weapon above the reference.
    /// </remarks>
    internal const float KnightWeaponDamage = 184;

    /// <summary>
    /// The average physical damage of an excellent Arrow Viper Bow +13 (250 to 274).
    /// </summary>
    internal const float ElfWeaponDamage = 262;

    /// <summary>
    /// The average physical damage of an excellent Dark Reign Blade +13 (189 to 216).
    /// </summary>
    internal const float GladiatorWeaponDamage = 202.5f;

    /// <summary>
    /// 100 plus the staff rise of an excellent Staff of Kundun +13 (117 %), for the Wizard and the energy Gladiator.
    /// </summary>
    internal const float StaffWeaponDamage = 217;

    /// <summary>
    /// The damage factor of attacks on players which start while a teleport hides the attacker.
    /// </summary>
    /// <remarks>
    /// Without it, a Wizard who teleported whenever he could and cast in the meantime won 94 to 100 % of the duels against the Elf
    /// and both Gladiators. No matchup factor fixes that, because it would hit every other Wizard as well.
    /// With this value, and without the slow of Ice Storm, the tactic wins about as many duels as the usual ones.
    /// With the slow it still won 72 to 82 % from 7 to 30 resets.
    /// </remarks>
    internal const float VanishedDamageFactor = 0.15f;

    /// <summary>
    /// The factor of the Knight's combo bonus against players.
    /// </summary>
    /// <remarks>
    /// With the full bonus, the balance depended on the hands of the player: in the recorded fights on the live server the Knights completed
    /// 57 % of their combos, flawless players in the simulation 85 %. A table which gave the flawless Knight equal chances
    /// left the average one 19 to 42 % of his duels. With half of the bonus and more damage for all hits, the gap between
    /// both is about half as big at 1 and 7 resets.
    /// </remarks>
    internal const float ComboBonusFactor = 0.5f;

    /// <summary>
    /// The damage factors of the arrows of one Multi-Shot which hit the same player, from the first arrow on.
    /// </summary>
    /// <remarks>
    /// A distant player is hit by one arrow, a near one by up to five. Without these factors, an Elf next to
    /// the opponent deals up to five times the damage of an Elf at range, and wins nearly every close duel against a Gladiator.
    /// With them, a near Multi-Shot deals 1.5 times the damage of a distant one. The Elf's factors against the Knight
    /// are calibrated with them, because the Elf fights the Knight at range.
    /// </remarks>
    internal static readonly float[] MultiShotRepeatedHitFactors = [1f, 0.3f, 0.1f, 0.05f, 0.05f];

    /// <summary>
    /// The damage factors of the hits of one Evil Spirit of the Wizard line which hit the same player.
    /// </summary>
    /// <remarks>
    /// The second hit lands with a chance of 0.7 to the power of the distance, so Evil Spirit deals about 1.5 hits
    /// on a near player and outranges every other spell. A Wizard who casts only Evil Spirit won about 58 % of the duels
    /// (65 % against the Knight, 61 % against the strength Gladiator), more than with any other spell the tables are
    /// calibrated with; with these factors about 50 %. The Gladiator's Evil Spirit isn't reduced: it was balanced, and a reduction made him lose most duels against the Knight.
    /// </remarks>
    internal static readonly float[] EvilSpiritRepeatedHitFactors = [1f, 0.6f];

    /// <summary>
    /// The <see cref="PvpEquipmentProfile.EquipmentGroup"/> of the sets from the Boxes of Kundun.
    /// </summary>
    private const byte KundunSets = 0;

    /// <summary>
    /// The <see cref="PvpEquipmentProfile.EquipmentGroup"/> of the exchange sets, which players upgrade from +9
    /// up to the <see cref="ClassicContentRestriction.MaximumItemLevel"/> with the Chaos Goblin.
    /// From +10 on they are a different group than the Kundun sets of the same level.
    /// </summary>
    private const byte ExchangeSets = 1;

    /// <summary>
    /// Creates the configuration of the <see cref="PvpClassBalancePlugIn"/>.
    /// </summary>
    /// <returns>The configuration.</returns>
    public static PvpClassBalanceConfiguration CreateConfiguration()
    {
        var configuration = new PvpClassBalanceConfiguration
        {
            LevelsPerReset = LevelsPerReset,
            PotionVitalityShare = PotionVitalityShare,
            PotionLimitDuration = TimeSpan.FromSeconds(PotionLimitSeconds),
            WeaponFactorExponent = WeaponFactorExponent,
            WeaponFactorStartStage = WeaponFactorStartStage,
            WeaponFactorFullStage = WeaponFactorFullStage,
            VanishedDamageFactor = VanishedDamageFactor,
            ComboBonusFactor = ComboBonusFactor,
        };
        configuration.WeaponReferences.Add(new PvpWeaponReference { CharacterClass = (byte)CharacterClassNumber.DarkWizard, WizardryDamage = StaffWeaponDamage });
        configuration.WeaponReferences.Add(new PvpWeaponReference { CharacterClass = (byte)CharacterClassNumber.DarkKnight, PhysicalDamage = KnightWeaponDamage });
        configuration.WeaponReferences.Add(new PvpWeaponReference { CharacterClass = (byte)CharacterClassNumber.FairyElf, PhysicalDamage = ElfWeaponDamage });
        configuration.WeaponReferences.Add(new PvpWeaponReference { CharacterClass = (byte)CharacterClassNumber.MagicGladiator, PhysicalDamage = GladiatorWeaponDamage, WizardryDamage = StaffWeaponDamage });
        configuration.VitalityDamages.Add(new PvpVitalityDamage { CharacterClass = (byte)CharacterClassNumber.DarkKnight, Exponent = KnightVitalityDamageExponent });
        foreach (var point in CreatePoints())
        {
            configuration.Points.Add(point);
        }

        AddMatchups(configuration);
        AddEquipmentProfiles(configuration);
        configuration.RepeatedHits.Add(new PvpRepeatedHitFactors
        {
            SkillNumber = (short)SkillNumber.MultiShot,
            Factors = MultiShotRepeatedHitFactors.ToList(),
        });
        configuration.RepeatedHits.Add(new PvpRepeatedHitFactors
        {
            SkillNumber = (short)SkillNumber.EvilSpirit,
            CharacterClass = (byte)CharacterClassNumber.DarkWizard,
            Factors = EvilSpiritRepeatedHitFactors.ToList(),
        });
        return configuration;
    }

    private static void AddEquipmentProfiles(PvpClassBalanceConfiguration configuration)
    {
        // Exchange armor and Kundun +5 weapons, from +9 up to the highest level of the Chaos Goblin.
        for (var level = (byte)9; level <= ClassicContentRestriction.MaximumItemLevel; level++)
        {
            Add(level, CharacterClassNumber.DarkKnight, 1, 0, 20, true, ExchangeSets); // Dragon, two Knight Blades
            Add(level, CharacterClassNumber.DarkWizard, 3, 5, 11, group: ExchangeSets); // Legendary, Staff of Kundun
            Add(level, CharacterClassNumber.FairyElf, 14, 4, 20, group: ExchangeSets); // Guardian, Arrow Viper Bow
            Add(level, CharacterClassNumber.MagicGladiator, 1, 0, 21, group: ExchangeSets); // Dragon, Dark Reign Blade
            Add(level, CharacterClassNumber.MagicGladiator, 1, 5, 11, group: ExchangeSets); // Dragon, Staff of Kundun
        }

        // The +10 loadouts use Kundun +4 sets and weapons, except for the +5 Power Slash blade.
        Add(10, CharacterClassNumber.DarkKnight, 17, 0, 17); // Dark Phoenix, Dark Breaker
        Add(10, CharacterClassNumber.DarkWizard, 18, 5, 9); // Grand Soul, Dragon Soul Staff
        Add(10, CharacterClassNumber.FairyElf, 19, 4, 19); // Divine, Great Reign Crossbow
        Add(10, CharacterClassNumber.MagicGladiator, 20, 0, 21); // Thunder Hawk, Dark Reign Blade
        Add(10, CharacterClassNumber.MagicGladiator, 20, 5, 8); // Thunder Hawk, Staff of Destruction

        // Kundun +5 armor and weapons. The box gives them at +0, so they also reach the highest level of the Chaos Goblin.
        for (var level = (byte)11; level <= ClassicContentRestriction.MaximumItemLevel; level++)
        {
            Add(level, CharacterClassNumber.DarkKnight, 21, 0, 20, true); // Great Dragon, two Knight Blades
            Add(level, CharacterClassNumber.DarkWizard, 22, 5, 11); // Dark Soul, Staff of Kundun
            Add(level, CharacterClassNumber.FairyElf, 24, 4, 20); // Red Spirit, Arrow Viper Bow
            Add(level, CharacterClassNumber.MagicGladiator, 23, 0, 21); // Hurricane, Dark Reign Blade
            Add(level, CharacterClassNumber.MagicGladiator, 23, 5, 11); // Hurricane, Staff of Kundun
        }

        void Add(byte level, CharacterClassNumber characterClass, short armor, byte weaponGroup, short weaponNumber, bool dualWield = false, byte group = KundunSets)
        {
            configuration.EquipmentProfiles.Add(new PvpEquipmentProfile
            {
                CharacterClass = (byte)characterClass,
                ItemLevel = level,
                EquipmentGroup = group,
                RequiresDualWield = dualWield,
                ArmorNumber = armor,
                RequiresHelmet = characterClass != CharacterClassNumber.MagicGladiator,
                WeaponGroup = weaponGroup,
                WeaponNumber = weaponNumber,
            });
        }
    }

    private static void AddMatchups(PvpClassBalanceConfiguration configuration)
    {
        // Keep the original balance through stage 300. The remaining points represent level 400
        // with 0, 1, 3, 7, 15, 30 and 55 resets, with equal weight for each equipment profile.
        // The Gladiator needs a larger adjustment against the Knight before the first reset.
        int[] stages = [300, 400, 500, 700, 1100, 1900, 3400, 5900];
        Add(CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1f, 1.28f, 1.05f, 1.14f, 1.12f, 1.26f, 1.41f, 1.38f]);
        Add(CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [1f, 1.18f, 1.19f, 1.20f, 1.29f, 1.34f, 1.27f, 1.25f]);
        Add(CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [1f, 1.16f, 1.11f, 1.03f, 0.96f, 1.09f, 1f, 1f]);
        Add(CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1f, 0.84f, 1f, 0.91f, 0.98f, 0.94f, 0.94f, 1.05f]);
        Add(CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1f, 1f, 0.93f, 0.95f, 1f, 1f, 1f, 1f]);
        Add(CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [1f, 0.93f, 0.94f, 0.84f, 0.91f, 0.94f, 1f, 1f]);
        Add(CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1f, 1.08f, 1.08f, 1.07f, 0.95f, 0.97f, 0.99f, 1.04f]);
        Add(CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [1f, 0.98f, 1.06f, 1.06f, 1.03f, 1.03f, 1.12f, 1.16f]);
        Add(CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [1f, 0.90f, 1f, 1.09f, 1.05f, 1.03f, 1f, 1.09f]);

        // Adjust the Gladiator's outgoing damage so physical skills and spells can be tuned separately
        // without guessing the opponent's build from equipment or stat thresholds.
        Add(CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1f, 1.61f, 1.52f, 1.29f, 1.33f, 1.53f, 1.40f, 1.43f], [1f, 1.29f, 1.16f, 1f, 1.05f, 1.01f, 1.16f, 1.34f]);
        Add(CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [1f, 1.16f, 1.26f, 1.13f, 1.08f, 1.01f, 0.89f, 0.81f], [1f, 1.09f, 0.97f, 0.88f, 0.86f, 0.88f, 0.93f, 0.93f]);
        Add(CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1f, 0.94f, 1.04f, 0.97f, 0.90f, 0.94f, 0.95f, 1.14f], [1f, 0.99f, 0.89f, 0.83f, 0.85f, 0.79f, 0.80f, 0.84f]);
        Add(CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1f, 1.08f, 1.18f, 1.10f, 1.16f, 1f, 1f, 1f], [1f, 1.09f, 1f, 0.91f, 0.86f, 1f, 1f, 1f]);

        // One adjustment per class against every opponent, from the duels with the timing of the game client.
        // A hit shock doesn't interrupt the bow shots of the Elf, and the Knight loses the most time by walking and failed combos.
        // The lower resets need their own values: with the values of the high resets, the Knight won 79 % of the duels at reset 0.
        AdjustClass(CharacterClassNumber.DarkKnight, [1f, 0.95f, 0.95f, 1.05f, 1.15f, 1.15f, 1.15f, 1.25f]);
        AdjustClass(CharacterClassNumber.DarkWizard, [1f, 1f, 1f, 1f, 1.05f, 1.05f, 1.05f, 1.05f]);
        AdjustClass(CharacterClassNumber.FairyElf, [1f, 1f, 1f, 0.90f, 0.85f, 0.85f, 0.85f, 0.80f]);
        AdjustClass(CharacterClassNumber.MagicGladiator, [1f, 1f, 1f, 0.95f, 0.90f, 0.90f, 0.90f, 0.90f], [1f, 1.10f, 1.10f, 1.05f, 1.10f, 1.10f, 1.10f, 1.10f]);

        // The duels behind the class adjustments used one fixed way to play each class, and counted a Death Stab twice until the hit player
        // had moved away. With single hits and the best tactics on both sides, the Knight won 39 % of his duels and the energy Gladiator 57 %.
        // These factors bring every pairing to about 50 %, on average over flawless, good and average players with the standard stats and
        // the main equipment of each stage. They only fit together with the VanishedDamageFactor and the ComboBonusFactor.
        // These players don't always choose the best answer to the opponent: a good one plays by habit in 40 % of the duels and an average one
        // in 75 %, with the skills which the players use in the recorded fights on the live server.
        // The best answers include the Wizard who casts Ice Storm or Lightning and teleports as soon as he can: without that, he looked weaker than he is.
        // A flawless Knight still wins more than half of his duels against the Gladiators and an average one less, because he misses combos.
        // At low resets, the Knight and the Wizard both deal more damage to each other, otherwise up to 80 % of their duels had no winner after two minutes.
        // The players of these duels have the speed of their items on top of the limited speed by agility, so the factors only fit together with
        // the ClassicSpeedLimit since its third version.
        AdjustPairing(CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1f, 1.63f, 2.12f, 1.80f, 1.62f, 1.29f, 1.19f, 1.38f]);
        AdjustPairing(CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [1f, 1.59f, 1.56f, 1.41f, 1.30f, 1.35f, 1.54f, 1.36f]);
        AdjustPairing(CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [1f, 1.54f, 1.63f, 1.61f, 1.68f, 1.70f, 1.87f, 1.82f]);
        AdjustPairing(CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1f, 1.34f, 1.16f, 1.11f, 0.97f, 0.99f, 1f, 0.81f]);
        AdjustPairing(CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1f, 0.97f, 0.97f, 0.93f, 0.88f, 0.87f, 0.92f, 0.89f]);
        AdjustPairing(CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [1f, 1.06f, 1.06f, 1.04f, 0.99f, 0.99f, 0.96f, 0.97f]);
        AdjustPairing(CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1f, 0.80f, 0.80f, 0.89f, 0.98f, 0.95f, 0.83f, 0.93f]);
        AdjustPairing(CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [1f, 1.03f, 1.03f, 1.08f, 1.15f, 1.14f, 1.09f, 1.11f]);
        AdjustPairing(CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [1f, 1.01f, 1.05f, 0.99f, 1.02f, 0.99f, 0.96f, 0.99f]);
        AdjustPairing(CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1f, 0.86f, 0.79f, 0.86f, 0.86f, 0.79f, 0.77f, 0.82f], [1f, 0.93f, 0.87f, 0.86f, 0.79f, 0.85f, 0.72f, 0.72f]);
        AdjustPairing(CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [1f, 0.95f, 0.93f, 0.96f, 1.05f, 1.09f, 1.19f, 1.23f], [1f, 0.93f, 0.94f, 0.95f, 0.95f, 0.94f, 0.91f, 0.88f]);
        AdjustPairing(CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1f, 1.01f, 0.97f, 1.08f, 1.04f, 1.10f, 1.17f, 1.07f], [1f, 0.97f, 0.93f, 0.98f, 0.93f, 0.93f, 0.92f, 0.96f]);
        AdjustPairing(CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1f, 0.96f, 0.95f, 1.03f, 0.96f, 1.11f, 1.07f, 1.06f], [1f, 1.05f, 1.05f, 0.98f, 1.05f, 0.90f, 0.94f, 0.94f]);

        // Only physical Gladiator attacks receive the +9 adjustment. At low resets
        // a Knight with exchange armor needs less incoming damage than at high resets.
        float[] neutral = [1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f];
        Exchange(9, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1f, 0.83f, 0.86f, 0.94f, 1f, 1.16f, 1.16f, 1.10f], neutral);
        Exchange(9, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [1f, 1.06f, 1.07f, 1.09f, 1.08f, 1.04f, 1.04f, 1.04f], neutral);
        Exchange(9, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1f, 1.09f, 1.09f, 1.09f, 1.11f, 1.13f, 1.13f, 1.10f], neutral);
        Exchange(9, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1f, 1.10f, 1.09f, 1.09f, 1.10f, 1.08f, 1.08f, 1.08f], neutral);

        // The exchange sets upgraded with the Chaos Goblin. Each class line gets one factor against every class line,
        // for the stages from level 400 with 0 resets on. The Gladiator's physical factor applies to the strength build,
        // its wizardry factor to the energy build. The higher the level, the more the strength Gladiator needs.
        Upgraded(10, ExchangeSets, [1.36f, 1.21f, 1.15f, 1.05f, 0.91f, 0.98f, 0.97f], [0.95f, 0.99f, 0.94f, 0.98f, 1.00f, 0.97f, 0.98f], [0.89f, 0.91f, 0.95f, 0.94f, 1.01f, 1.00f, 0.99f], [1.04f, 1.06f, 1.06f, 1.07f, 1.11f, 1.07f, 1.07f], [0.85f, 0.90f, 0.92f, 0.96f, 0.97f, 0.98f, 0.99f]);
        Upgraded(11, ExchangeSets, [1.20f, 1.15f, 1.07f, 0.98f, 0.93f, 0.95f, 0.95f], [0.95f, 1.00f, 0.89f, 0.95f, 0.97f, 0.93f, 0.97f], [0.90f, 0.91f, 0.96f, 0.98f, 1.01f, 1.01f, 0.97f], [1.12f, 1.10f, 1.12f, 1.12f, 1.10f, 1.12f, 1.12f], [0.87f, 0.87f, 0.94f, 0.91f, 1.00f, 1.00f, 0.99f]);
        Upgraded(12, ExchangeSets, [1.02f, 1.04f, 1.01f, 0.97f, 0.92f, 0.91f, 0.90f], [0.97f, 0.97f, 0.91f, 0.90f, 0.96f, 0.96f, 0.95f], [0.93f, 0.97f, 0.93f, 0.99f, 1.00f, 1.01f, 1.03f], [1.22f, 1.16f, 1.13f, 1.15f, 1.14f, 1.14f, 1.10f], [0.90f, 0.88f, 1.00f, 0.94f, 0.99f, 1.00f, 1.02f]);
        Upgraded(13, ExchangeSets, [0.77f, 0.90f, 0.90f, 0.90f, 0.86f, 0.90f, 0.91f], [1.03f, 0.97f, 0.92f, 0.94f, 0.96f, 0.92f, 0.96f], [1.05f, 1.05f, 1.02f, 1.00f, 1.06f, 1.04f, 1.01f], [1.31f, 1.20f, 1.19f, 1.18f, 1.17f, 1.19f, 1.17f], [0.91f, 0.91f, 0.96f, 0.94f, 0.97f, 0.98f, 0.97f]);

        // The Kundun +5 sets upgraded with the Chaos Goblin, in the same way.
        Upgraded(12, KundunSets, [0.76f, 0.70f, 0.89f, 0.96f, 1.01f, 1.01f, 1.02f], [0.94f, 0.93f, 1.00f, 0.97f, 0.98f, 0.98f, 0.99f], [1.11f, 1.23f, 1.02f, 0.97f, 1.04f, 1.06f, 1.02f], [1.10f, 1.14f, 1.03f, 0.95f, 0.96f, 0.99f, 1.00f], [1.16f, 1.09f, 1.06f, 1.16f, 1.02f, 0.97f, 0.97f]);
        Upgraded(13, KundunSets, [0.68f, 0.59f, 0.81f, 0.92f, 1.00f, 1.03f, 1.02f], [0.88f, 0.89f, 1.00f, 0.97f, 0.97f, 0.94f, 0.95f], [1.20f, 1.33f, 1.08f, 1.00f, 1.02f, 1.09f, 1.05f], [1.14f, 1.19f, 1.08f, 0.96f, 0.97f, 0.98f, 1.02f], [1.21f, 1.20f, 1.07f, 1.17f, 1.05f, 0.97f, 0.97f]);

        // Multipliers relative to the regular matchup table. The crossbow needs more help
        // against a Knight's combo at low resets than at the end of progression.
        Gear(10, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1f, 1.02f, 1.01f, 1f, 1f, 1.01f, 1.02f, 1.02f]);
        Gear(10, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [1f, 0.80f, 0.84f, 0.93f, 0.88f, 0.89f, 0.93f, 0.98f]);
        // The Great Reign Crossbow of the +10 Elf shoots a sixth Multi-Shot arrow. Both center arrows hit a distant player with
        // the full factor (see MultiShotRepeatedHitFactors), so this crossbow doesn't need the higher factors against the Knight.
        Gear(10, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1f, 0.99f, 0.94f, 0.86f, 0.95f, 0.88f, 0.86f, 0.78f]);
        Gear(10, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [1f, 0.90f, 0.90f, 0.92f, 0.95f, 0.94f, 0.95f, 0.96f]);
        Gear(10, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1f, 0.99f, 0.97f, 0.93f, 0.92f, 0.91f, 0.91f, 0.91f], [1f, 1f, 1f, 0.99f, 0.98f, 0.95f, 0.95f, 0.94f]);
        Gear(10, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [1f, 0.97f, 0.94f, 0.93f, 0.94f, 0.93f, 0.93f, 0.94f], [1f, 0.98f, 0.98f, 1f, 1f, 0.98f, 0.96f, 0.95f]);
        Gear(10, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1f, 0.98f, 0.98f, 0.98f, 0.98f, 0.96f, 0.97f, 0.97f], [1f, 0.93f, 0.98f, 1f, 1f, 0.97f, 0.97f, 0.97f]);

        // Only damage against the +11 Wizard changes. Keep the other six pairings intact.
        Gear(11, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1f, 1f, 1f, 0.99f, 0.98f, 0.99f, 1.03f, 1.02f]);
        Gear(11, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [1f, 1f, 1f, 1f, 1f, 1.02f, 1.04f, 1.04f]);
        Gear(11, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [1f, 1.11f, 1.06f, 1f, 0.98f, 1f, 1f, 1.03f], [1f, 1.10f, 1.10f, 1.10f, 1.10f, 1.07f, 1.03f, 1f]);

        // Matchups which the class factors can't even out before the characters reach their full stats:
        // one multiplier for 0 and 1 resets, one for 3 and one for 7 resets, on top of the factors above.
        // They have to follow all other equipment factors, because they multiply the existing points.
        // exchange +9
        LowResets(9, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [0.96f, 0.97f, 0.98f]);
        LowResets(9, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1.03f, 0.98f, 0.97f]);
        LowResets(9, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [1.04f, 1.04f, 1.02f]);
        LowResets(9, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1.04f, 1.03f, 1.02f]);
        LowResets(9, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [1.13f, 1.12f, 1.02f]);
        LowResets(9, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [1.17f, 1.09f, 1.07f]);
        LowResets(9, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [0.97f, 1.02f, 1.03f]);
        LowResets(9, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [0.88f, 0.89f, 0.98f]);
        LowResets(9, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [0.98f, 1.02f, 1.02f]);
        LowResets(9, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [0.98f, 1.04f, 1.03f], [0.98f, 0.93f, 0.96f]);
        LowResets(9, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1.06f, 1.06f, 1.02f], [0.81f, 0.87f, 0.92f]);
        LowResets(9, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1.03f, 1.02f, 1.02f], [0.99f, 0.96f, 0.95f]);
        LowResets(9, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1.06f, 1.01f, 1.00f], [0.94f, 0.99f, 1.00f]);

        // exchange +10
        LowResets(10, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1.02f, 1.08f, 1.02f]);
        LowResets(10, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [0.99f, 0.98f, 0.95f]);
        LowResets(10, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [0.98f, 0.99f, 0.99f]);
        LowResets(10, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [0.98f, 0.92f, 0.98f]);
        LowResets(10, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [0.97f, 1.04f, 1.06f]);
        LowResets(10, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [1.02f, 0.97f, 1.04f]);
        LowResets(10, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [1.01f, 1.02f, 1.05f]);
        LowResets(10, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1.03f, 0.96f, 0.94f]);
        LowResets(10, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [0.96f, 1.00f, 1.05f]);
        LowResets(10, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [0.99f, 1.02f, 1.01f], [1.04f, 0.99f, 1.00f]);
        LowResets(10, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [0.98f, 1.05f, 0.97f], [1.00f, 0.98f, 0.99f]);
        LowResets(10, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1.01f, 1.00f, 1.00f], [1.02f, 1.00f, 0.95f]);
        LowResets(10, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1.03f, 0.98f, 1.01f], [0.97f, 1.01f, 0.99f]);

        // exchange +11
        LowResets(11, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1.02f, 1.08f, 1.03f]);
        LowResets(11, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1.01f, 0.99f, 0.99f]);
        LowResets(11, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [0.95f, 1.00f, 0.97f]);
        LowResets(11, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [0.98f, 0.93f, 0.97f]);
        LowResets(11, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [0.98f, 1.04f, 1.06f]);
        LowResets(11, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [1.02f, 1.00f, 1.03f]);
        LowResets(11, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [0.99f, 1.01f, 1.01f]);
        LowResets(11, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1.02f, 0.97f, 0.95f]);
        LowResets(11, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [0.99f, 0.99f, 0.99f]);
        LowResets(11, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [1.00f, 1.00f, 1.00f], [1.06f, 1.00f, 1.03f]);
        LowResets(11, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [0.97f, 0.99f, 0.98f], [1.01f, 1.01f, 0.98f]);
        LowResets(11, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1.00f, 0.97f, 1.01f], [1.01f, 1.04f, 1.00f]);
        LowResets(11, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1.02f, 0.97f, 0.98f], [0.98f, 1.03f, 1.02f]);

        // exchange +12
        LowResets(12, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1.02f, 1.10f, 1.14f]);
        LowResets(12, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1.01f, 0.95f, 1.00f]);
        LowResets(12, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [0.95f, 0.98f, 0.99f]);
        LowResets(12, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [0.98f, 0.91f, 0.88f]);
        LowResets(12, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [0.95f, 1.04f, 1.04f]);
        LowResets(12, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [1.02f, 1.00f, 1.05f]);
        LowResets(12, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [0.99f, 1.05f, 0.99f]);
        LowResets(12, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1.05f, 0.96f, 0.96f]);
        LowResets(12, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [0.98f, 1.02f, 1.00f]);
        LowResets(12, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [1.00f, 1.04f, 0.99f], [1.05f, 0.98f, 1.02f]);
        LowResets(12, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [0.96f, 1.02f, 1.00f], [1.01f, 0.98f, 0.96f]);
        LowResets(12, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1.03f, 1.00f, 0.98f], [0.99f, 0.98f, 1.01f]);
        LowResets(12, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [0.99f, 1.00f, 1.01f], [1.00f, 1.00f, 0.99f]);

        // exchange +13
        LowResets(13, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1.00f, 1.07f, 1.09f]);
        LowResets(13, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1.01f, 0.97f, 0.96f]);
        LowResets(13, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [1.00f, 1.00f, 0.96f]);
        LowResets(13, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1.00f, 0.93f, 0.92f]);
        LowResets(13, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [0.96f, 1.02f, 1.02f]);
        LowResets(13, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [0.98f, 1.01f, 1.05f]);
        LowResets(13, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [0.99f, 1.03f, 1.04f]);
        LowResets(13, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1.04f, 0.98f, 0.98f]);
        LowResets(13, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [0.97f, 1.00f, 1.02f]);
        LowResets(13, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [0.99f, 0.99f, 1.01f], [1.01f, 1.01f, 1.04f]);
        LowResets(13, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1.01f, 1.02f, 0.97f], [1.01f, 0.97f, 0.98f]);
        LowResets(13, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1.00f, 0.98f, 0.98f], [1.03f, 1.02f, 0.99f]);
        LowResets(13, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1.01f, 0.98f, 0.99f], [0.99f, 1.02f, 1.01f]);

        // Kundun +4 sets at +10
        LowResets(10, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [0.98f, 1.02f, 1.05f]);
        LowResets(10, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1.00f, 0.99f, 0.98f]);
        LowResets(10, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [1.02f, 1.01f, 1.00f]);
        LowResets(10, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1.02f, 0.98f, 0.95f]);
        LowResets(10, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [1.01f, 1.01f, 0.99f]);
        LowResets(10, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [1.03f, 1.00f, 1.03f]);
        LowResets(10, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [1.00f, 1.01f, 1.02f]);
        LowResets(10, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [0.99f, 0.99f, 1.01f]);
        LowResets(10, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [1.03f, 0.98f, 0.98f]);
        LowResets(10, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [0.97f, 0.96f, 1.00f], [1.02f, 1.03f, 1.00f]);
        LowResets(10, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [0.98f, 1.00f, 0.98f], [0.99f, 1.01f, 0.99f]);
        LowResets(10, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1.00f, 0.96f, 1.00f], [0.97f, 1.06f, 1.02f]);
        LowResets(10, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1.03f, 0.96f, 0.94f], [0.97f, 1.04f, 1.07f]);

        // Kundun +5 sets at +11
        LowResets(11, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1.00f, 1.02f, 1.03f]);
        LowResets(11, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [0.99f, 1.02f, 0.98f]);
        LowResets(11, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1.00f, 0.98f, 0.97f]);
        LowResets(11, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [0.98f, 1.04f, 1.04f]);
        LowResets(11, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [0.81f, 0.94f, 0.99f]);
        LowResets(11, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1.02f, 0.96f, 0.96f]);
        LowResets(11, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [1.04f, 0.98f, 0.94f]);
        LowResets(11, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [0.98f, 0.96f, 1.00f], [1.04f, 1.02f, 1.02f]);
        LowResets(11, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1.09f, 0.98f, 0.96f], [1.13f, 1.08f, 1.05f]);
        LowResets(11, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [0.96f, 0.96f, 0.95f], [1.00f, 1.06f, 1.11f]);
        LowResets(11, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [0.98f, 0.97f, 0.90f], [1.02f, 1.03f, 1.11f]);

        // Kundun +5 sets at +12
        LowResets(12, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1.00f, 1.01f, 1.04f]);
        LowResets(12, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1.05f, 1.00f, 0.99f]);
        LowResets(12, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [0.98f, 1.02f, 0.98f]);
        LowResets(12, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1.00f, 0.99f, 0.96f]);
        LowResets(12, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [1.10f, 1.08f, 1.05f]);
        LowResets(12, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [0.87f, 0.95f, 1.00f]);
        LowResets(12, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [0.95f, 1.00f, 1.01f]);
        LowResets(12, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [0.91f, 0.93f, 0.95f]);
        LowResets(12, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [1.03f, 1.05f, 1.00f]);
        LowResets(12, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [0.99f, 0.95f, 1.02f], [1.03f, 1.03f, 1.00f]);
        LowResets(12, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1.08f, 1.04f, 1.04f], [1.06f, 1.01f, 0.96f]);
        LowResets(12, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [0.98f, 0.97f, 1.02f], [0.99f, 0.98f, 0.98f]);
        LowResets(12, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [0.99f, 1.05f, 0.98f], [1.01f, 0.96f, 1.02f]);

        // Kundun +5 sets at +13
        LowResets(13, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1.00f, 1.00f, 1.05f]);
        LowResets(13, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1.03f, 1.00f, 0.97f]);
        LowResets(13, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [1.02f, 1.03f, 0.98f]);
        LowResets(13, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1.00f, 1.00f, 0.95f]);
        LowResets(13, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [1.04f, 1.06f, 1.04f]);
        LowResets(13, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [0.83f, 0.91f, 1.02f]);
        LowResets(13, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [0.97f, 1.00f, 1.03f]);
        LowResets(13, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [0.96f, 0.95f, 0.96f]);
        LowResets(13, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [1.07f, 1.09f, 1.00f]);
        LowResets(13, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [1.01f, 0.95f, 1.02f], [0.97f, 1.02f, 1.00f]);
        LowResets(13, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1.12f, 1.07f, 1.04f], [1.07f, 1.02f, 0.94f]);
        LowResets(13, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [0.98f, 0.94f, 1.01f], [0.95f, 0.97f, 0.99f]);
        LowResets(13, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1.01f, 1.05f, 0.99f], [0.99f, 0.95f, 1.01f]);

        // The same duels as for AdjustPairing, with both players in the other equipment of the same level and source. One factor for each stage
        // from level 400 with 0 resets on; 1 where this equipment is too good or too weak for the stage to be played, and where it was the main one.
        // They have to follow LowResets, because they multiply the existing points as well.
        // exchange +9
        AdjustEquipment(9, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1.08f, 1.02f, 0.98f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(9, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [1.03f, 0.97f, 1.01f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(9, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [1.03f, 1.01f, 1.01f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(9, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [0.92f, 0.98f, 1.02f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(9, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1f, 1.03f, 1.01f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(9, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [1f, 1f, 0.98f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(9, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [0.97f, 1.04f, 0.99f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(9, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [1f, 0.97f, 0.99f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(9, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1.04f, 0.99f, 1.04f, 1f, 1f, 1f, 1f], [0.90f, 0.98f, 0.94f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(9, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [1.04f, 1f, 1.02f, 1f, 1f, 1f, 1f], [0.97f, 0.99f, 1.02f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(9, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1f, 0.98f, 0.99f, 1f, 1f, 1f, 1f], [0.99f, 1.02f, 1f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(9, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1.03f, 0.99f, 0.98f, 1f, 1f, 1f, 1f], [0.97f, 1.01f, 1.02f, 1f, 1f, 1f, 1f]);

        // exchange +10
        AdjustEquipment(10, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1f, 1f, 1f, 0.98f, 1f, 1f, 1f]);
        AdjustEquipment(10, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [1f, 1f, 1f, 0.96f, 1f, 1f, 1f]);
        AdjustEquipment(10, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [1f, 1f, 1f, 0.97f, 1f, 1f, 1f]);
        AdjustEquipment(10, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1f, 1f, 1f, 1.02f, 1f, 1f, 1f]);
        AdjustEquipment(10, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1f, 1f, 1f, 1.02f, 1f, 1f, 1f]);
        AdjustEquipment(10, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1f, 1f, 1f, 1.04f, 1f, 1f, 1f]);
        AdjustEquipment(10, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [1f, 1f, 1f, 0.98f, 1f, 1f, 1f]);
        AdjustEquipment(10, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1f, 1f, 1f, 1.05f, 1f, 1f, 1f], [1f, 1f, 1f, 1.01f, 1f, 1f, 1f]);
        AdjustEquipment(10, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1f, 1f, 1f, 0.98f, 1f, 1f, 1f], [1f, 1f, 1f, 1.02f, 1f, 1f, 1f]);

        // exchange +11
        AdjustEquipment(11, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1f, 1.02f, 0.98f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(11, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [0.93f, 0.96f, 1.02f, 1f, 1f, 0.98f, 1f]);
        AdjustEquipment(11, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [1.01f, 0.97f, 1.01f, 1f, 1f, 0.98f, 1f]);
        AdjustEquipment(11, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1f, 0.98f, 1.02f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(11, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [0.96f, 0.95f, 1.01f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(11, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [1.01f, 0.99f, 1.02f, 1f, 1f, 1.02f, 1f]);
        AdjustEquipment(11, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1.07f, 1.04f, 0.98f, 1f, 1f, 1.03f, 1f]);
        AdjustEquipment(11, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [1.04f, 1.05f, 0.99f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(11, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [0.98f, 0.97f, 1.01f, 1f, 1f, 0.99f, 1f]);
        AdjustEquipment(11, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1.02f, 1.01f, 1.02f, 1f, 1f, 1.05f, 1f], [0.97f, 1.05f, 0.94f, 1f, 1f, 1f, 1f]);
        AdjustEquipment(11, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [0.97f, 1f, 0.97f, 1f, 1f, 1.01f, 1f], [1.01f, 1.03f, 1f, 1f, 1f, 0.96f, 1f]);
        AdjustEquipment(11, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [0.99f, 1f, 1.01f, 1f, 1f, 1.03f, 1f], [1.06f, 1.08f, 0.97f, 1f, 1f, 0.99f, 1f]);

        // exchange +12
        AdjustEquipment(12, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1f, 1f, 1.01f, 1.07f, 0.99f, 1.03f, 0.93f]);
        AdjustEquipment(12, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [1f, 1f, 0.99f, 1.02f, 0.97f, 1.01f, 1.05f]);
        AdjustEquipment(12, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1f, 1f, 0.99f, 0.93f, 1.01f, 0.97f, 1.09f]);
        AdjustEquipment(12, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [1f, 1f, 1f, 1f, 0.98f, 0.97f, 0.99f]);
        AdjustEquipment(12, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1f, 1f, 1.01f, 0.98f, 1.03f, 0.99f, 0.95f]);
        AdjustEquipment(12, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [1f, 1f, 0.98f, 0.99f, 1.02f, 0.99f, 0.98f]);
        AdjustEquipment(12, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1f, 1f, 1.04f, 1.02f, 1.01f, 1.02f, 1.03f], [1f, 1f, 0.94f, 1.02f, 1f, 0.97f, 1f]);
        AdjustEquipment(12, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [1f, 1f, 1.04f, 1.01f, 1.02f, 1.07f, 0.98f], [1f, 1f, 0.98f, 1f, 1.01f, 0.98f, 1.03f]);
        AdjustEquipment(12, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1f, 1f, 1.04f, 1.01f, 0.94f, 0.98f, 1.02f], [1f, 1f, 0.99f, 1.01f, 1.01f, 1.02f, 1.01f]);
        AdjustEquipment(12, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1f, 1f, 1.01f, 0.98f, 0.99f, 1.01f, 1f], [1f, 1f, 0.99f, 1.02f, 1.01f, 0.99f, 1f]);

        // exchange +13
        AdjustEquipment(13, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1f, 1f, 1f, 1f, 0.98f, 1f, 0.92f]);
        AdjustEquipment(13, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [1f, 1f, 1f, 1f, 1.02f, 1f, 1.04f]);
        AdjustEquipment(13, ExchangeSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [1f, 1f, 1f, 1f, 1.01f, 1f, 0.97f]);
        AdjustEquipment(13, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1f, 1f, 1f, 1f, 1.02f, 1f, 1.09f]);
        AdjustEquipment(13, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1f, 1f, 1f, 1f, 1.01f, 1f, 0.97f]);
        AdjustEquipment(13, ExchangeSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [1f, 1f, 1f, 1f, 0.98f, 1f, 0.97f]);
        AdjustEquipment(13, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1f, 1f, 1f, 1f, 0.98f, 1f, 0.97f]);
        AdjustEquipment(13, ExchangeSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [1f, 1f, 1f, 1f, 0.99f, 1f, 1.03f]);
        AdjustEquipment(13, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1f, 1f, 1f, 1f, 0.93f, 1f, 1f], [1f, 1f, 1f, 1f, 1.04f, 1f, 1.05f]);
        AdjustEquipment(13, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [1f, 1f, 1f, 1f, 0.99f, 1f, 0.96f], [1f, 1f, 1f, 1f, 1.04f, 1f, 1.09f]);
        AdjustEquipment(13, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1f, 1f, 1f, 1f, 0.98f, 1f, 0.95f], [1f, 1f, 1f, 1f, 1.06f, 1f, 1.04f]);
        AdjustEquipment(13, ExchangeSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1f, 1f, 1f, 1f, 0.97f, 1f, 0.98f], [1f, 1f, 1f, 1f, 1.02f, 1f, 1.02f]);

        // Kundun +10
        AdjustEquipment(10, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1.05f, 1.01f, 1.02f, 1.10f, 1f, 1f, 1f]);
        AdjustEquipment(10, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [0.97f, 1.03f, 0.98f, 1.13f, 1f, 1f, 1f]);
        AdjustEquipment(10, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [0.89f, 0.92f, 1.03f, 1.05f, 1f, 1f, 1f]);
        AdjustEquipment(10, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [0.96f, 0.99f, 0.98f, 0.91f, 1f, 1f, 1f]);
        AdjustEquipment(10, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [0.94f, 0.98f, 0.93f, 0.99f, 1f, 1f, 1f]);
        AdjustEquipment(10, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1.03f, 0.98f, 1.02f, 0.89f, 1f, 1f, 1f]);
        AdjustEquipment(10, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [1.06f, 1.02f, 1.07f, 1.01f, 1f, 1f, 1f]);
        AdjustEquipment(10, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [0.96f, 0.94f, 1.06f, 1.07f, 1f, 1f, 1f]);
        AdjustEquipment(10, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1f, 0.96f, 0.93f, 0.98f, 1f, 1f, 1f], [1.27f, 1.23f, 1.02f, 0.92f, 1f, 1f, 1f]);
        AdjustEquipment(10, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [0.96f, 0.93f, 1.04f, 1.02f, 1f, 1f, 1f], [1.05f, 1.10f, 0.98f, 0.97f, 1f, 1f, 1f]);
        AdjustEquipment(10, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [0.87f, 0.90f, 0.94f, 0.91f, 1f, 1f, 1f], [1.23f, 1.25f, 0.94f, 0.95f, 1f, 1f, 1f]);
        AdjustEquipment(10, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [0.93f, 0.90f, 0.96f, 1.04f, 1f, 1f, 1f], [1.07f, 1.11f, 1.04f, 0.97f, 1f, 1f, 1f]);

        // Kundun +11
        AdjustEquipment(11, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1.11f, 1.02f, 1.03f, 1.09f, 1.11f, 1.14f, 1f]);
        AdjustEquipment(11, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [0.89f, 0.99f, 1.04f, 1.07f, 1.01f, 1.01f, 1f]);
        AdjustEquipment(11, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [0.84f, 0.83f, 0.99f, 1.08f, 1.03f, 1f, 1f]);
        AdjustEquipment(11, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [0.91f, 0.98f, 0.97f, 0.91f, 0.91f, 0.88f, 1f]);
        AdjustEquipment(11, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1.02f, 1.03f, 0.98f, 0.98f, 1.01f, 1.01f, 1f]);
        AdjustEquipment(11, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [1f, 1.02f, 0.98f, 1.02f, 1f, 1f, 1f]);
        AdjustEquipment(11, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1.12f, 1.01f, 0.96f, 0.93f, 0.99f, 0.99f, 1f]);
        AdjustEquipment(11, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [0.98f, 0.97f, 1.02f, 1.03f, 0.99f, 0.99f, 1f]);
        AdjustEquipment(11, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [0.89f, 0.89f, 0.98f, 1.03f, 1.01f, 1f, 1f]);
        AdjustEquipment(11, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [0.94f, 0.94f, 0.96f, 0.94f, 0.92f, 0.98f, 1f], [1.50f, 1.55f, 1.05f, 0.90f, 1.01f, 1.02f, 1f]);
        AdjustEquipment(11, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [0.95f, 0.87f, 1.04f, 1.01f, 1.02f, 1.08f, 1f], [1.04f, 1.11f, 1.02f, 0.95f, 0.98f, 0.94f, 1f]);
        AdjustEquipment(11, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [0.92f, 0.94f, 0.95f, 1.02f, 0.93f, 1.01f, 1f], [1.37f, 1.35f, 1.10f, 0.93f, 1.05f, 1f, 1f]);
        AdjustEquipment(11, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [0.93f, 0.88f, 0.91f, 1.05f, 0.95f, 1.03f, 1f], [1.09f, 1.13f, 1.10f, 0.95f, 1.05f, 0.97f, 1f]);

        // Kundun +12
        AdjustEquipment(12, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1f, 1f, 1f, 1.10f, 1.04f, 1.13f, 1.05f]);
        AdjustEquipment(12, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, [1f, 1f, 1f, 1.04f, 0.98f, 1.04f, 0.99f]);
        AdjustEquipment(12, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [1f, 1f, 1f, 1.15f, 1.04f, 1.01f, 1f]);
        AdjustEquipment(12, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1f, 1f, 1f, 0.91f, 0.96f, 0.88f, 0.95f]);
        AdjustEquipment(12, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1f, 1f, 1f, 0.96f, 1.01f, 1.01f, 0.99f]);
        AdjustEquipment(12, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.MagicGladiator, [1f, 1f, 1f, 1.03f, 0.99f, 0.98f, 0.98f]);
        AdjustEquipment(12, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkKnight, [1f, 1f, 1f, 0.96f, 1.02f, 0.96f, 1.01f]);
        AdjustEquipment(12, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [1f, 1f, 1f, 1.04f, 0.99f, 0.99f, 1.01f]);
        AdjustEquipment(12, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [1f, 1f, 1f, 1.03f, 1.01f, 1f, 0.99f]);
        AdjustEquipment(12, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1f, 1f, 1f, 0.93f, 0.93f, 0.99f, 0.99f], [1f, 1f, 1f, 0.81f, 0.99f, 0.99f, 1.03f]);
        AdjustEquipment(12, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [1f, 1f, 1f, 1.04f, 1f, 1.09f, 1.03f], [1f, 1f, 1f, 0.92f, 1.01f, 0.96f, 1.02f]);
        AdjustEquipment(12, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1f, 1f, 1f, 1.01f, 0.98f, 1f, 1.01f], [1f, 1f, 1f, 0.90f, 1f, 1.02f, 1.01f]);
        AdjustEquipment(12, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1f, 1f, 1f, 1.08f, 0.99f, 1.03f, 1f], [1f, 1f, 1f, 0.93f, 1.01f, 0.97f, 1f]);

        // Kundun +13
        AdjustEquipment(13, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.DarkWizard, [1f, 1f, 1f, 1f, 1.06f, 1.11f, 1f]);
        AdjustEquipment(13, KundunSets, CharacterClassNumber.DarkKnight, CharacterClassNumber.MagicGladiator, [1f, 1f, 1f, 1f, 1.10f, 1.04f, 1f]);
        AdjustEquipment(13, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, [1f, 1f, 1f, 1f, 0.94f, 0.91f, 1f]);
        AdjustEquipment(13, KundunSets, CharacterClassNumber.DarkWizard, CharacterClassNumber.FairyElf, [1f, 1f, 1f, 1f, 0.98f, 1.04f, 1f]);
        AdjustEquipment(13, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.DarkWizard, [1f, 1f, 1f, 1f, 1.02f, 0.97f, 1f]);
        AdjustEquipment(13, KundunSets, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator, [1f, 1f, 1f, 1f, 1.06f, 0.97f, 1f]);
        AdjustEquipment(13, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkKnight, [1f, 1f, 1f, 1f, 0.84f, 0.98f, 1f], [1f, 1f, 1f, 1f, 0.97f, 0.95f, 1f]);
        AdjustEquipment(13, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.DarkWizard, [1f, 1f, 1f, 1f, 1.04f, 1.06f, 1f], [1f, 1f, 1f, 1f, 0.97f, 0.97f, 1f]);
        AdjustEquipment(13, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.FairyElf, [1f, 1f, 1f, 1f, 0.93f, 1.06f, 1f], [1f, 1f, 1f, 1f, 0.97f, 1f, 1f]);
        AdjustEquipment(13, KundunSets, CharacterClassNumber.MagicGladiator, CharacterClassNumber.MagicGladiator, [1f, 1f, 1f, 1f, 1f, 1.03f, 1f], [1f, 1f, 1f, 1f, 1f, 0.97f, 1f]);

        void Add(CharacterClassNumber attacker, CharacterClassNumber defender, float[] physical, float[]? wizardry = null)
            => AddPoints(configuration.Matchups, attacker, defender, physical, wizardry);

        void AdjustClass(CharacterClassNumber attacker, float[] physical, float[]? wizardry = null)
            => Adjust(configuration.Matchups.Where(p => p.CharacterClass == (byte)attacker), physical, wizardry);

        void AdjustPairing(CharacterClassNumber attacker, CharacterClassNumber defender, float[] physical, float[]? wizardry = null)
            => Adjust(configuration.Matchups.Where(p => p.CharacterClass == (byte)attacker && p.DefenderClass == (byte)defender), physical, wizardry);

        void Adjust(IEnumerable<PvpMatchupPoint> points, float[] physical, float[]? wizardry)
        {
            foreach (var point in points)
            {
                var index = Array.IndexOf(stages, point.Stage);
                point.PhysicalDamageFactor = MathF.Round(point.PhysicalDamageFactor * physical[index], 3);
                point.WizardryDamageFactor = MathF.Round(point.WizardryDamageFactor * (wizardry ?? physical)[index], 3);
            }
        }

        void Gear(byte level, CharacterClassNumber attacker, CharacterClassNumber defender, float[] physical, float[]? wizardry = null)
            => AddPoints(configuration.EquipmentMatchups, attacker, defender, physical, wizardry, level);

        void Exchange(byte level, CharacterClassNumber attacker, CharacterClassNumber defender, float[] physical, float[]? wizardry = null)
            => AddPoints(configuration.EquipmentMatchups, attacker, defender, physical, wizardry, level, ExchangeSets);

        void Upgraded(byte level, byte group, float[] knight, float[] wizard, float[] elf, float[] gladiatorPhysical, float[] gladiatorWizardry)
        {
            foreach (var defender in new[] { CharacterClassNumber.DarkWizard, CharacterClassNumber.DarkKnight, CharacterClassNumber.FairyElf, CharacterClassNumber.MagicGladiator })
            {
                AddPoints(configuration.EquipmentMatchups, CharacterClassNumber.DarkKnight, defender, [1f, .. knight], null, level, group);
                AddPoints(configuration.EquipmentMatchups, CharacterClassNumber.DarkWizard, defender, [1f, .. wizard], null, level, group);
                AddPoints(configuration.EquipmentMatchups, CharacterClassNumber.FairyElf, defender, [1f, .. elf], null, level, group);
                AddPoints(configuration.EquipmentMatchups, CharacterClassNumber.MagicGladiator, defender, [1f, .. gladiatorPhysical], [1f, .. gladiatorWizardry], level, group);
            }
        }

        void LowResets(byte level, byte group, CharacterClassNumber attacker, CharacterClassNumber defender, float[] physical, float[]? wizardry = null)
        {
            // 0 and 1 resets share the first value, and nothing changes above 7 resets.
            static float[] Spread(float[] factors) => [factors[0], factors[0], factors[1], factors[2], 1f, 1f, 1f];

            AdjustEquipment(level, group, attacker, defender, Spread(physical), wizardry is null ? null : Spread(wizardry));
        }

        void AdjustEquipment(byte level, byte group, CharacterClassNumber attacker, CharacterClassNumber defender, float[] physical, float[]? wizardry = null)
        {
            bool Matches(PvpMatchupPoint point) => point.ItemLevel == level && point.EquipmentGroup == group
                && point.CharacterClass == (byte)attacker && point.DefenderClass == (byte)defender;

            if (!configuration.EquipmentMatchups.Any(Matches))
            {
                AddPoints(configuration.EquipmentMatchups, attacker, defender, [1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f], null, level, group);
            }

            foreach (var point in configuration.EquipmentMatchups.Where(Matches))
            {
                // The factors start at level 400 with 0 resets, which is the second stage.
                var index = Array.IndexOf(stages, point.Stage) - 1;
                if (index >= 0)
                {
                    point.PhysicalDamageFactor = MathF.Round(point.PhysicalDamageFactor * physical[index], 3);
                    point.WizardryDamageFactor = MathF.Round(point.WizardryDamageFactor * (wizardry ?? physical)[index], 3);
                }
            }
        }

        void AddPoints(ICollection<PvpMatchupPoint> points, CharacterClassNumber attacker, CharacterClassNumber defender, float[] physical, float[]? wizardry, byte? level = null, byte group = KundunSets)
        {
            for (var i = 0; i < stages.Length; i++)
            {
                points.Add(new PvpMatchupPoint
                {
                    CharacterClass = (byte)attacker,
                    DefenderClass = (byte)defender,
                    ItemLevel = level,
                    EquipmentGroup = group,
                    Stage = stages[i],
                    PhysicalDamageFactor = physical[i],
                    WizardryDamageFactor = (wizardry ?? physical)[i],
                });
            }
        }
    }

    private static IEnumerable<PvpClassBalancePoint> CreatePoints()
    {
        float[] knight = [0.99f, 0.81f, 0.89f, 0.64f, 0.78f, 0.85f, 0.88f, 0.85f, 0.86f, 0.82f, 0.81f, 0.81f, 0.83f];
        float[] wizard = [3.40f, 2.74f, 1.93f, 1.94f, 1.52f, 1.37f, 1.26f, 1.26f, 1.27f, 1.26f, 1.27f, 1.26f, 1.24f];
        float[] elf = [0.77f, 0.57f, 0.80f, 1.13f, 1.07f, 1.05f, 1.02f, 0.99f, 0.97f, 0.96f, 0.95f, 0.95f, 0.94f];
        float[] gladiatorPhysical = [0.48f, 0.55f, 0.59f, 0.68f, 0.70f, 0.69f, 0.66f, 0.73f, 0.78f, 0.81f, 0.82f, 0.83f, 0.82f];
        float[] gladiatorWizardry = [0.82f, 1.56f, 1.23f, 1.09f, 1.17f, 1.20f, 1.27f, 1.22f, 1.25f, 1.24f, 1.24f, 1.21f, 1.23f];
        int[] stages = [100, 200, 300, 400, 500, 700, 900, 1400, 1900, 2400, 3400, 4400, 5900];

        for (var i = 0; i < stages.Length; i++)
        {
            yield return Point(CharacterClassNumber.DarkKnight, stages[i], knight[i], knight[i]);
            yield return Point(CharacterClassNumber.DarkWizard, stages[i], wizard[i], wizard[i]);
            yield return Point(CharacterClassNumber.FairyElf, stages[i], elf[i], elf[i]);
            yield return Point(CharacterClassNumber.MagicGladiator, stages[i], gladiatorPhysical[i], gladiatorWizardry[i]);
        }
    }

    private static PvpClassBalancePoint Point(CharacterClassNumber characterClass, int stage, float physical, float wizardry) => new()
    {
        CharacterClass = (byte)characterClass,
        Stage = stage,
        PhysicalDamageFactor = physical,
        WizardryDamageFactor = wizardry,
    };
}
