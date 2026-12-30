// <copyright file="ClassicClassBalance.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.Persistence.Initialization.CharacterClasses;

/// <summary>
/// Balances the classes of the classic server against each other. The values were found with a
/// simulation of duels between optimized characters of all classes (level 400, 0 to 55 resets)
/// with the damage calculation of the server, counting the time to kill: the time of one attack
/// is the animation time of the client, which depends on the attack or magic speed. It's assumed
/// that the Blade Knight lands his combo in half to three quarters of his attack rotations.
/// <list type="bullet">
///   <item>The Soul Master's Soul Barrier reached its maximum of 70 % damage decrease from about
///         10 resets on, which made him nearly unbeatable in PvP. It's limited to 50 % now.
///         It doesn't decrease the bonus damage of the Knight's combo, so he needs more than the 45 %
///         which were enough without combos.</item>
///   <item>The Magic Gladiator's skill damage multiplier of 2 also applied to his spells, so they
///         hit twice as hard as the spells of a wizard with the same energy. His wizardry base damage
///         is lowered instead. Because all classes got the same points per reset, he fell behind
///         at many resets; he gets more points per reset now, like he gets more points per level.</item>
///   <item>The spells of the wizards and the Magic Gladiator take longer than the attacks of the
///         Knight and the Elf. Without resets they didn't reach the maximum magic speed and were
///         far behind; they get twice the magic speed per agility now.</item>
///   <item>The Elf lost every duel matchup. Her damage and her PvP attack rate are raised.</item>
///   <item>The Knight's skill damage multiplier grew with energy without a limit, and Swell Life
///         tripled his health at many resets, so he was the strongest class at 55 resets. His
///         multiplier stops at <see cref="KnightSkillMultiplierMaximum"/> and Swell Life doubles
///         the health at most.</item>
///   <item>The strength Magic Gladiator has the damage formula of the Knight, but neither his combo nor
///         his skill multiplier growth, and less defense. He lost every duel matchup by far (time to kill
///         ratio 0.33 to 0.61). He gets more physical base damage, defense and skill multiplier per strength
///         now. The energy Magic Gladiator has little strength and his spells don't use the physical base
///         damage, so he stays as he is.</item>
/// </list>
/// </summary>
public static class ClassicClassBalance
{
    /// <summary>
    /// The maximum damage decrease by the Soul Barrier. The Season 6 data allows 70 %.
    /// </summary>
    internal const float SoulBarrierMaximumDecrement = 0.5f;

    /// <summary>
    /// The factor of the Magic Gladiator's wizardry base damage. It applies before the defense
    /// and the skill damage multiplier of 2, which stays for his physical skills.
    /// </summary>
    internal const float MagicGladiatorWizardryBaseDamageFactor = 0.75f;

    /// <summary>
    /// The points the Magic Gladiator gets per reset count. The other classes get
    /// <see cref="ClassicPlugInDefaults.ClassicPointsPerReset"/>.
    /// </summary>
    internal const int MagicGladiatorPointsPerReset = 600;

    /// <summary>
    /// The magic speed the Magic Gladiator gets per agility point. The Season 6 data gives 0.05 (1 per 20 agility).
    /// </summary>
    internal const float MagicGladiatorMagicSpeedPerAgility = 0.1f;

    /// <summary>
    /// The minimum physical base damage the Magic Gladiator gets per strength point. The Season 6 data gives 1/6.
    /// </summary>
    internal const float MagicGladiatorMinimumPhysicalDamagePerStrength = 1f / 4;

    /// <summary>
    /// The maximum physical base damage the Magic Gladiator gets per strength point. The Season 6 data gives 1/4.
    /// </summary>
    internal const float MagicGladiatorMaximumPhysicalDamagePerStrength = 3f / 8;

    /// <summary>
    /// The defense the Magic Gladiator gets per strength point. The Season 6 data gives none.
    /// </summary>
    internal const float MagicGladiatorDefensePerStrength = 0.06f;

    /// <summary>
    /// The skill damage multiplier the Magic Gladiator gets per strength point, on top of his base of 2.
    /// The Season 6 data gives none. It's limited by <see cref="KnightSkillMultiplierMaximum"/>, too.
    /// </summary>
    internal const float MagicGladiatorSkillMultiplierPerStrength = 0.00003f;

    /// <summary>
    /// The magic speed the wizards get per agility point. The Season 6 data gives 0.1 (1 per 10 agility).
    /// </summary>
    internal const float WizardMagicSpeedPerAgility = 0.2f;

    /// <summary>
    /// The factors of the damage of the wizards to ordinary monsters by their resets, see <see cref="MonsterDamageByClassPlugIn"/>.
    /// </summary>
    /// <remarks>
    /// The spells of the wizards have no skill damage multiplier, while the Magic Gladiator has 2 and the Knight up to 3.8, depending on
    /// the energy. The PvP balance evens that out between players, but nothing did it for monsters. The gap grows with the resets: with equal
    /// gear, an energy Magic Gladiator dealt 1.24 times the damage per second of a Soul Master to a single monster with 1 reset, 1.59 times with 5,
    /// 1.67 times with 10 and 1.78 times with 20 resets. One factor for all would make the wizards with few resets stronger than the other classes.
    /// With these factors he deals 7 to 18 % more to a single monster, and both kill about the same number of monsters on a farm spot.
    /// </remarks>
    internal static readonly IReadOnlyList<(int Resets, float Factor)> WizardMonsterDamageFactors = [(1, 1.15f), (5, 1.35f), (10, 1.5f)];

    /// <summary>
    /// The factor of all damage of the Elf. The Season 6 data has no factor (1).
    /// </summary>
    internal const float ElfAttackDamageFactor = 1.2f;

    /// <summary>
    /// The PvP attack rate the Elf gets per agility point. The Season 6 data gives 0.6.
    /// </summary>
    internal const float ElfPvpAttackRatePerAgility = 1.0f;

    /// <summary>
    /// The Knight's skill damage multiplier without energy, as in the Season 6 data.
    /// </summary>
    internal const float KnightSkillMultiplier = 2f;

    /// <summary>
    /// The Knight's skill damage multiplier per energy point. The Season 6 data gives 0.001 (+100 % per 1000 energy).
    /// </summary>
    internal const float KnightSkillMultiplierPerEnergy = 0.0018f;

    /// <summary>
    /// The highest skill damage multiplier. Only the Knight's multiplier grows above 2, so it only limits him.
    /// The Season 6 data has no limit.
    /// </summary>
    internal const float KnightSkillMultiplierMaximum = 3.8f;

    /// <summary>
    /// The highest health increase by Swell Life (1 = +100 %). The Season 6 data allows +200 %.
    /// </summary>
    internal const float SwellLifeMaximumHealthIncrease = 1f;

    private static readonly CharacterClassNumber[] KnightClasses = [CharacterClassNumber.DarkKnight, CharacterClassNumber.BladeKnight, CharacterClassNumber.BladeMaster];

    private static readonly CharacterClassNumber[] WizardClasses = [CharacterClassNumber.DarkWizard, CharacterClassNumber.SoulMaster, CharacterClassNumber.GrandMaster];

    private static readonly CharacterClassNumber[] ElfClasses = [CharacterClassNumber.FairyElf, CharacterClassNumber.MuseElf, CharacterClassNumber.HighElf];

    private static readonly CharacterClassNumber[] MagicGladiatorClasses = [CharacterClassNumber.MagicGladiator, CharacterClassNumber.DuelMaster];

    /// <summary>
    /// Applies the class balance to the configuration. Applying it again changes nothing.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(IContext context, GameConfiguration gameConfiguration)
    {
        Stats.SoulBarrierReceiveDecrement.GetPersistent(gameConfiguration).MaximumValue = SoulBarrierMaximumDecrement;
        Stats.SkillMultiplier.GetPersistent(gameConfiguration).MaximumValue = KnightSkillMultiplierMaximum;
        foreach (var swellLife in gameConfiguration.MagicEffects
                     .SelectMany(effect => effect.PowerUpDefinitions)
                     .Where(powerUp => powerUp.TargetAttribute?.Id == Stats.SwellLifeHealthIncrease.Id && powerUp.Boost is not null))
        {
            swellLife.Boost!.MaximumValue = SwellLifeMaximumHealthIncrease;
        }

        foreach (var characterClass in GetClasses(gameConfiguration, WizardClasses))
        {
            SetOperand(characterClass, Stats.MagicSpeed, Stats.TotalAgility, WizardMagicSpeedPerAgility);
        }

        foreach (var characterClass in GetClasses(gameConfiguration, MagicGladiatorClasses))
        {
            SetBaseValue(context, gameConfiguration, characterClass, Stats.WizardryBaseDmgIncrease, MagicGladiatorWizardryBaseDamageFactor);
            SetBaseValue(context, gameConfiguration, characterClass, Stats.PointsPerReset, MagicGladiatorPointsPerReset);
            SetOperand(characterClass, Stats.MagicSpeed, Stats.TotalAgility, MagicGladiatorMagicSpeedPerAgility);
            SetOperand(characterClass, Stats.MinimumPhysBaseDmg, Stats.TotalStrength, MagicGladiatorMinimumPhysicalDamagePerStrength);
            SetOperand(characterClass, Stats.MaximumPhysBaseDmg, Stats.TotalStrength, MagicGladiatorMaximumPhysicalDamagePerStrength);
            SetOrAddOperand(context, gameConfiguration, characterClass, Stats.DefenseBase, Stats.TotalStrength, MagicGladiatorDefensePerStrength);
            SetOrAddOperand(context, gameConfiguration, characterClass, Stats.SkillMultiplier, Stats.TotalStrength, MagicGladiatorSkillMultiplierPerStrength);
        }

        foreach (var characterClass in GetClasses(gameConfiguration, ElfClasses))
        {
            SetBaseValue(context, gameConfiguration, characterClass, Stats.AttackDamageIncrease, ElfAttackDamageFactor);
            SetOperand(characterClass, Stats.AttackRatePvp, Stats.TotalAgility, ElfPvpAttackRatePerAgility);
        }

        foreach (var characterClass in GetClasses(gameConfiguration, KnightClasses))
        {
            SetBaseValue(context, gameConfiguration, characterClass, Stats.SkillMultiplier, KnightSkillMultiplier);
            SetOperand(characterClass, Stats.SkillMultiplier, Stats.TotalEnergy, KnightSkillMultiplierPerEnergy);
        }
    }

    /// <summary>
    /// Creates the configuration of the <see cref="MonsterDamageByClassPlugIn"/> with the <see cref="WizardMonsterDamageFactors"/>.
    /// </summary>
    /// <returns>The configuration.</returns>
    public static MonsterDamageByClassConfiguration CreateMonsterDamageConfiguration()
        => new()
        {
            Classes = WizardClasses
                .SelectMany(number => WizardMonsterDamageFactors.Select(step => new MonsterDamageByClassConfiguration.ClassDamageFactor { ClassNumber = (byte)number, Resets = step.Resets, DamageFactor = step.Factor }))
                .ToList(),
        };

    private static IEnumerable<CharacterClass> GetClasses(GameConfiguration gameConfiguration, CharacterClassNumber[] numbers)
    {
        return gameConfiguration.CharacterClasses.Where(c => numbers.Contains((CharacterClassNumber)c.Number));
    }

    private static void SetBaseValue(IContext context, GameConfiguration gameConfiguration, CharacterClass characterClass, AttributeDefinition attribute, float value)
    {
        var existing = characterClass.BaseAttributeValues.Where(v => v.Definition?.Id == attribute.Id).ToList();
        if (existing.Count == 1 && Math.Abs(existing[0].Value - value) < 0.00001f)
        {
            return;
        }

        var aggregateType = existing.FirstOrDefault()?.AggregateType ?? AggregateType.AddRaw;
        foreach (var old in existing)
        {
            characterClass.BaseAttributeValues.Remove(old);
        }

        characterClass.BaseAttributeValues.Add(context.CreateNew<ConstValueAttribute>(value, attribute.GetPersistent(gameConfiguration), aggregateType));
    }

    private static void SetOrAddOperand(IContext context, GameConfiguration gameConfiguration, CharacterClass characterClass, AttributeDefinition target, AttributeDefinition input, float operand)
    {
        if (characterClass.AttributeCombinations.Any(r => r.TargetAttribute?.Id == target.Id && r.InputAttribute?.Id == input.Id))
        {
            SetOperand(characterClass, target, input, operand);
            return;
        }

        characterClass.AttributeCombinations.Add(CharacterClassHelper.CreateAttributeRelationship(context, gameConfiguration, target, operand, input));
    }

    private static void SetOperand(CharacterClass characterClass, AttributeDefinition target, AttributeDefinition input, float operand)
    {
        foreach (var relationship in characterClass.AttributeCombinations.Where(r => r.TargetAttribute?.Id == target.Id && r.InputAttribute?.Id == input.Id))
        {
            relationship.InputOperand = operand;
        }
    }
}
