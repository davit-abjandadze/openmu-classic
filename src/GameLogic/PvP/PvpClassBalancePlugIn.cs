// <copyright file="PvpClassBalancePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using System.Runtime.InteropServices;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Multiplies the damage which players deal to other players by factors of their class, opponent and stage
/// (level and resets). The damage against monsters stays as it is.
/// </summary>
/// <remarks>
/// <para>
/// The classes grow differently with their level, resets and the items they can get,
/// so one set of attribute values can't balance them at every stage of the game.
/// </para>
/// <para>
/// The equipment factors depend on the attacker's own gear, whatever the defender wears. Each slot of the
/// attacker's set counts with the factor of its piece's item level, and the factor is the average of the slots.
/// A slot without an excellent piece of the set, or with a level the set has no profile for, counts as 1.
/// So upgrading one piece moves the factor by one share instead of switching a whole table on or off,
/// and two players with sets of different levels or sources each keep the factors of their own set.
/// </para>
/// <para>
/// The weapon factor reduces the damage of a weapon which is weaker than the reference of the class line, also between
/// players of the same class line, see <see cref="PvpClassBalanceConfiguration.WeaponFactorExponent"/>.
/// </para>
/// <para>
/// Players of the same class line only get equipment factors against each other when they use weapons of different
/// groups, like the two builds of the Magic Gladiator. Otherwise, the duel is decided by their gear alone.
/// </para>
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.PvpClassBalancePlugIn_Name), Description = nameof(PlugInResources.PvpClassBalancePlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("5C0A3E71-2B6D-4F18-9A4E-7D3B1C8F6E25")]
public class PvpClassBalancePlugIn : IFeaturePlugIn, ISupportCustomConfiguration<PvpClassBalanceConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <summary>
    /// How long after a teleport an attack still counts as one of the hidden player.
    /// </summary>
    /// <remarks>
    /// The client hides its player until it gets the message about the appearance, so the last attack of the hidden player
    /// arrives when the server already shows him. Then the client plays the end of the teleport for about 100 ms
    /// before the player can attack again, so the first attack of the visible player always arrives later than this.
    /// </remarks>
    private static readonly TimeSpan AppearanceDelay = TimeSpan.FromMilliseconds(100);

    private PvpClassBalanceConfiguration? _configuration;

    private IReadOnlyDictionary<byte, PvpClassBalancePoint[]> _pointsByClass = new Dictionary<byte, PvpClassBalancePoint[]>();
    private IReadOnlyDictionary<(byte Attacker, byte Defender), PvpMatchupPoint[]> _matchups = new Dictionary<(byte, byte), PvpMatchupPoint[]>();
    private IReadOnlyDictionary<(byte Attacker, byte Defender, byte Level, byte Group), PvpMatchupPoint[]> _equipmentMatchups = new Dictionary<(byte, byte, byte, byte), PvpMatchupPoint[]>();
    private IReadOnlyDictionary<byte, EquipmentSet[]> _sets = new Dictionary<byte, EquipmentSet[]>();
    private IReadOnlyDictionary<(short Skill, byte? ClassLine), float[]> _repeatedHits = new Dictionary<(short, byte?), float[]>();
    private IReadOnlyDictionary<byte, PvpWeaponReference> _weaponReferences = new Dictionary<byte, PvpWeaponReference>();
    private IReadOnlyDictionary<byte, float> _vitalityExponents = new Dictionary<byte, float>();

    /// <inheritdoc />
    public PvpClassBalanceConfiguration? Configuration
    {
        get
        {
            return this._configuration;
        }

        set
        {
            this._configuration = value;
            this._pointsByClass = (value?.Points ?? [])
                .GroupBy(point => point.CharacterClass)
                .ToDictionary(group => group.Key, group => group.OrderBy(point => point.Stage).ToArray());
            this._matchups = GroupMatchups(value?.Matchups ?? []);
            var profiles = value?.EquipmentProfiles ?? [];
            this._sets = GroupSets(profiles);
            var levels = profiles.Select(profile => profile.ItemLevel).Distinct().ToArray();
            this._equipmentMatchups = (value?.EquipmentMatchups ?? [])
                .Where(point => point.ItemLevel.HasValue || levels.Length == 1)
                .GroupBy(point => (point.CharacterClass, point.DefenderClass, point.ItemLevel ?? levels[0], point.EquipmentGroup))
                .ToDictionary(group => group.Key, group => group.OrderBy(point => point.Stage).ToArray());
            this._repeatedHits = (value?.RepeatedHits ?? [])
                .Where(entry => entry.Factors is { Count: > 0 })
                .GroupBy(entry => (entry.SkillNumber, entry.CharacterClass is { } classNumber ? GetClassLine(classNumber) : (byte?)null))
                .ToDictionary(group => group.Key, group => group.Last().Factors.ToArray());
            this._weaponReferences = (value?.WeaponReferences ?? [])
                .GroupBy(reference => GetClassLine(reference.CharacterClass))
                .ToDictionary(group => group.Key, group => group.Last());
            this._vitalityExponents = (value?.VitalityDamages ?? [])
                .GroupBy(entry => GetClassLine(entry.CharacterClass))
                .ToDictionary(group => group.Key, group => group.Last().Exponent);
        }
    }

    /// <summary>
    /// Gets the damage factors of the repeated hits which one use of the skill lands on the same player,
    /// see <see cref="PvpClassBalanceConfiguration.RepeatedHits"/>.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <param name="skill">The skill.</param>
    /// <returns>The factors from the first hit on; <c>null</c>, if the plugin is deactivated or has no factors for the skill.</returns>
    public static IReadOnlyList<float>? GetRepeatedHitFactors(Player attacker, Skill skill)
    {
        var classLine = attacker.SelectedCharacter?.CharacterClass is { } characterClass ? GetClassLine(characterClass.Number) : (byte?)null;
        return attacker.GameContext.FeaturePlugIns.GetPlugIn<PvpClassBalancePlugIn>()?.GetRepeatedHitFactors(skill.Number, classLine);
    }

    /// <summary>
    /// Gets the factor of the damage to other players of an attack which starts now,
    /// see <see cref="PvpClassBalanceConfiguration.VanishedDamageFactor"/>.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <returns>The factor; 1, if no teleport hides the player or hid him just now, or the plugin is deactivated.</returns>
    public static float GetVanishedDamageFactor(Player attacker)
        => attacker.IsTeleporting || DateTime.UtcNow < attacker.LastTeleportEnd + AppearanceDelay
            ? attacker.GameContext.FeaturePlugIns.GetPlugIn<PvpClassBalancePlugIn>()?._configuration?.VanishedDamageFactor ?? 1
            : 1;

    /// <summary>
    /// Gets the factor of the damage of a hit which lands at once, see <see cref="GetVanishedDamageFactor(Player)"/>.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <param name="target">The target.</param>
    /// <returns>The factor; 1, if the target isn't a player.</returns>
    public static float GetVanishedDamageFactor(Player attacker, IAttackable target)
        => target is Player ? GetVanishedDamageFactor(attacker) : 1;

    /// <summary>
    /// Gets the factor of the combo bonus of a hit on another player, see <see cref="PvpClassBalanceConfiguration.ComboBonusFactor"/>.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <returns>The factor; 1, if the plugin is deactivated.</returns>
    public static float GetComboBonusFactor(Player attacker)
        => attacker.GameContext.FeaturePlugIns.GetPlugIn<PvpClassBalancePlugIn>()?._configuration?.ComboBonusFactor ?? 1;

    /// <summary>
    /// Gets the factor of the damage which the player deals to another player.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <param name="damageType">The type of the damage.</param>
    /// <returns>The factor; 1, if the plugin is deactivated or has no points for the class of the player.</returns>
    public static float GetDamageFactor(Player attacker, DamageType damageType)
        => GetDamageFactor(attacker, damageType, null);

    /// <summary>
    /// Gets the attacker's damage factor including adjustments for the opposing class line.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <param name="damageType">The type of damage dealt by this attack.</param>
    /// <param name="defender">The opposing player, if known.</param>
    /// <returns>The combined damage factor.</returns>
    public static float GetDamageFactor(Player attacker, DamageType damageType, Player? defender)
    {
        if (attacker.GameContext.FeaturePlugIns.GetPlugIn<PvpClassBalancePlugIn>() is not { } plugIn
            || attacker.SelectedCharacter?.CharacterClass is not { } characterClass
            || attacker.Attributes is not { } attributes)
        {
            return 1;
        }

        var stage = attributes[Stats.Level] + (attributes[Stats.Resets] * (plugIn._configuration?.LevelsPerReset ?? 0));
        var defenderClass = defender?.SelectedCharacter?.CharacterClass;
        var isPhysical = damageType is not (DamageType.Wizardry or DamageType.Curse);
        var classLine = GetClassLine(characterClass.Number);
        var weaponDamage = isPhysical
            ? (attributes[Stats.MinimumPhysBaseDmgByWeapon] + attributes[Stats.MaximumPhysBaseDmgByWeapon]) / 2
            : 100 + attributes[Stats.StaffRise];
        return plugIn.GetDamageFactor(classLine, stage, isPhysical, defenderClass is null ? null : GetClassLine(defenderClass.Number), attacker.Inventory, defender?.Inventory)
            * plugIn.GetWeaponFactor(classLine, stage, isPhysical, weaponDamage)
            * plugIn.GetVitalityDamageFactor(defender);
    }

    /// <summary>
    /// Gets the factor of the health which a potion recovers for the player.
    /// </summary>
    /// <param name="player">The player who uses the potion.</param>
    /// <returns>
    /// The factor; 1, if the plugin is deactivated, has no <see cref="PvpClassBalanceConfiguration.PotionVitalityShare"/>,
    /// no player attacked the player within the <see cref="PvpClassBalanceConfiguration.PotionLimitDuration"/>,
    /// or the vitality of the player isn't above the share.
    /// </returns>
    /// <remarks>
    /// The health of the class is calculated with its base value and its relationships to the maximum health,
    /// once with the actual vitality and once with the vitality limited to the share of all stat points.
    /// The factor is the ratio of both, so bonuses which multiply the maximum health keep their effect.
    /// </remarks>
    public static double GetPotionHealthFactor(Player player)
    {
        if (player.GameContext.FeaturePlugIns.GetPlugIn<PvpClassBalancePlugIn>()?._configuration is not { PotionVitalityShare: > 0 } configuration
            || player.LastAttackByPlayer + configuration.PotionLimitDuration < DateTime.UtcNow)
        {
            return 1;
        }

        return GetLimitedHealthRatio(player, configuration.PotionVitalityShare);
    }

    /// <summary>
    /// Gets the factor of the damage which the player takes from another player because of the own vitality,
    /// see <see cref="PvpClassBalanceConfiguration.VitalityDamages"/>.
    /// </summary>
    /// <param name="defender">The player who takes the damage.</param>
    /// <returns>The factor, at least 1; 1, if the class line isn't listed or the vitality isn't above the <see cref="PvpClassBalanceConfiguration.PotionVitalityShare"/>.</returns>
    public float GetVitalityDamageFactor(Player? defender)
        => defender?.SelectedCharacter?.CharacterClass is { } characterClass
            && this._configuration is { PotionVitalityShare: > 0 } configuration
            && this._vitalityExponents.TryGetValue(GetClassLine(characterClass.Number), out var exponent)
                ? (float)Math.Pow(GetLimitedHealthRatio(defender, configuration.PotionVitalityShare), -exponent)
                : 1;

    /// <summary>
    /// Gets the damage factors of the repeated hits which one use of the skill lands on the same player.
    /// </summary>
    /// <param name="skillNumber">The number of the skill.</param>
    /// <returns>The factors for all classes from the first hit on; <c>null</c>, if there are none for the skill.</returns>
    public IReadOnlyList<float>? GetRepeatedHitFactors(short skillNumber)
        => this.GetRepeatedHitFactors(skillNumber, null);

    /// <summary>
    /// Gets the damage factors of the repeated hits of a skill on the same player for an attacker's class line.
    /// </summary>
    /// <param name="skillNumber">The skill number.</param>
    /// <param name="classLine">The number of the first class of the attacker's class line, if known.</param>
    /// <returns>The factors of the class line, else the ones for all classes; <c>null</c>, if there are none.</returns>
    public IReadOnlyList<float>? GetRepeatedHitFactors(short skillNumber, byte? classLine)
    {
        if (classLine is { } line && this._repeatedHits.TryGetValue((skillNumber, GetClassLine(line)), out var classFactors))
        {
            return classFactors;
        }

        return this._repeatedHits.TryGetValue((skillNumber, null), out var factors) ? factors : null;
    }

    /// <summary>
    /// Gets the factor of the damage of a class line at a stage.
    /// </summary>
    /// <param name="classLine">The number of the first class of the class line.</param>
    /// <param name="stage">The stage, see <see cref="PvpClassBalancePoint.Stage"/>.</param>
    /// <param name="isPhysical">If set to <c>true</c>, the factor of the physical damage is returned; otherwise, the one of the wizardry damage.</param>
    /// <returns>The interpolated factor; 1, if there are no points for the class line.</returns>
    public float GetDamageFactor(byte classLine, float stage, bool isPhysical)
        => this.GetDamageFactor(classLine, stage, isPhysical, null);

    /// <summary>
    /// Interpolates the class and matchup factors separately, so the two curves can use different stages.
    /// </summary>
    /// <param name="classLine">The class line of the attacker.</param>
    /// <param name="stage">The attacker's stage.</param>
    /// <param name="isPhysical">Whether this attack deals physical damage.</param>
    /// <param name="defenderLine">The class line of the defender, if known.</param>
    /// <returns>The combined multiplier, or one if the attacker has no class factors.</returns>
    public float GetDamageFactor(byte classLine, float stage, bool isPhysical, byte? defenderLine)
        => this.GetDamageFactor(classLine, stage, isPhysical, defenderLine, null, null);

    /// <summary>
    /// Calculates the PvP factor with the current equipment of the attacker.
    /// </summary>
    /// <param name="classLine">The attacker's class line.</param>
    /// <param name="stage">The attacker's stage.</param>
    /// <param name="isPhysical">Whether the attack deals physical damage.</param>
    /// <param name="defenderLine">The defender's class line.</param>
    /// <param name="attackerInventory">The attacker's inventory.</param>
    /// <param name="defenderInventory">The defender's inventory. It only matters when both players have the same class line.</param>
    /// <returns>The combined damage factor.</returns>
    public float GetDamageFactor(byte classLine, float stage, bool isPhysical, byte? defenderLine, IInventoryStorage? attackerInventory, IInventoryStorage? defenderInventory)
    {
        if (!this._pointsByClass.TryGetValue(classLine, out var points) || points.Length == 0)
        {
            return 1;
        }

        var factor = Interpolate(points, stage, isPhysical);
        if (defenderLine is { } defender && this._matchups.TryGetValue((classLine, defender), out var matchup))
        {
            factor *= Interpolate(matchup, stage, isPhysical);
        }

        if (defenderLine is { } opponent && attackerInventory is not null && this._equipmentMatchups.Count > 0)
        {
            factor *= this.GetEquipmentFactor(classLine, opponent, stage, isPhysical, attackerInventory, defenderInventory);
        }

        return factor;
    }

    /// <summary>
    /// Gets the weapon factor of the damage which a player deals to another player,
    /// see <see cref="PvpClassBalanceConfiguration.WeaponFactorExponent"/>.
    /// </summary>
    /// <param name="classLine">The attacker's class line.</param>
    /// <param name="stage">The attacker's stage.</param>
    /// <param name="isPhysical">Whether the attack deals physical damage.</param>
    /// <param name="weaponDamage">
    /// The weapon damage of the attacker: the average of the minimum and maximum physical damage of the weapons for physical damage,
    /// 100 plus the staff rise for wizardry damage.
    /// </param>
    /// <returns>The factor, at most 1; 1, if the weapon factor is off or the class line has no reference for the damage type.</returns>
    public float GetWeaponFactor(byte classLine, float stage, bool isPhysical, float weaponDamage)
    {
        if (this._configuration is not { WeaponFactorExponent: > 0 } configuration
            || stage < configuration.WeaponFactorStartStage
            || !this._weaponReferences.TryGetValue(GetClassLine(classLine), out var reference))
        {
            return 1;
        }

        var referenceDamage = isPhysical ? reference.PhysicalDamage : reference.WizardryDamage;
        if (referenceDamage <= 0 || weaponDamage >= referenceDamage)
        {
            return 1;
        }

        var exponent = configuration.WeaponFactorExponent;
        if (configuration.WeaponFactorFullStage > configuration.WeaponFactorStartStage && stage < configuration.WeaponFactorFullStage)
        {
            exponent *= (stage - configuration.WeaponFactorStartStage) / (configuration.WeaponFactorFullStage - configuration.WeaponFactorStartStage);
        }

        return MathF.Pow(Math.Max(weaponDamage, 1) / referenceDamage, exponent);
    }

    /// <inheritdoc />
    public object CreateDefaultConfig()
    {
        return new PvpClassBalanceConfiguration();
    }

    private static Dictionary<(byte Attacker, byte Defender), PvpMatchupPoint[]> GroupMatchups(IEnumerable<PvpMatchupPoint> points)
        => points.GroupBy(point => (point.CharacterClass, point.DefenderClass))
            .ToDictionary(group => group.Key, group => group.OrderBy(point => point.Stage).ToArray());

    private static Dictionary<byte, EquipmentSet[]> GroupSets(IEnumerable<PvpEquipmentProfile> profiles)
    {
        var sets = new List<EquipmentSet>();
        foreach (var profile in profiles)
        {
            var set = sets.Find(set => set.Model.IsSameSet(profile));
            if (set is null)
            {
                set = new EquipmentSet(profile);
                sets.Add(set);
            }

            set.Levels.Add(profile.ItemLevel);
        }

        return sets.GroupBy(set => set.Model.CharacterClass).ToDictionary(group => group.Key, group => group.ToArray());
    }

    /// <summary>
    /// Finds the set of which the player wears the most pieces. The first set wins a tie.
    /// </summary>
    private static EquipmentSet? FindSet(EquipmentSet[] sets, IInventoryStorage inventory)
    {
        EquipmentSet? result = null;
        var most = 0;
        foreach (var set in sets)
        {
            var pieces = set.Model.CountPieces(inventory);
            if (pieces > most)
            {
                result = set;
                most = pieces;
            }
        }

        return result;
    }

    /// <summary>
    /// Gets the item group of the first set weapon which the player holds, to tell builds of one class line apart.
    /// </summary>
    private static byte? GetWeaponGroup(EquipmentSet[] sets, IInventoryStorage? inventory)
    {
        if (inventory is not null)
        {
            foreach (var set in sets)
            {
                if (set.Model.HoldsWeapon(inventory))
                {
                    return set.Model.WeaponGroup;
                }
            }
        }

        return null;
    }

    private static float Interpolate(PvpClassBalancePoint[] points, float stage, bool isPhysical)
    {
        float Factor(PvpClassBalancePoint point) => isPhysical ? point.PhysicalDamageFactor : point.WizardryDamageFactor;

        if (stage <= points[0].Stage)
        {
            return Factor(points[0]);
        }

        for (var i = 1; i < points.Length; i++)
        {
            var upper = points[i];
            if (stage <= upper.Stage)
            {
                var lower = points[i - 1];
                var share = (stage - lower.Stage) / (upper.Stage - lower.Stage);
                return Factor(lower) + ((Factor(upper) - Factor(lower)) * share);
            }
        }

        return Factor(points[^1]);
    }

    /// <summary>
    /// Gets the class line of a class: the number of its first class. Each class line has four class numbers.
    /// </summary>
    private static byte GetClassLine(byte classNumber) => (byte)(classNumber & ~3);

    /// <summary>
    /// Gets the health of the player with the vitality limited to the share of all stat points, as a part of the actual health.
    /// </summary>
    private static double GetLimitedHealthRatio(Player player, float share)
    {
        if (player.SelectedCharacter?.CharacterClass is not { } characterClass
            || player.Attributes is not { } attributes)
        {
            return 1;
        }

        var vitality = attributes[Stats.TotalVitality];
        var points = attributes[Stats.TotalStrength] + attributes[Stats.TotalAgility] + vitality + attributes[Stats.TotalEnergy] + attributes[Stats.TotalLeadership];
        var limit = share * points;
        if (vitality <= limit)
        {
            return 1;
        }

        double health = characterClass.BaseAttributeValues
            .Where(value => value.Definition == Stats.MaximumHealth && value.AggregateType == AggregateType.AddRaw)
            .Sum(value => value.Value);
        double vitalityHealth = 0;
        foreach (var relationship in characterClass.AttributeCombinations)
        {
            if (relationship is { AggregateType: AggregateType.AddRaw, InputOperator: InputOperator.Multiply, OperandAttribute: null, InputAttribute: { } input }
                && relationship.TargetAttribute == Stats.MaximumHealth)
            {
                var part = relationship.InputOperand * attributes[input];
                health += part;
                if (input == Stats.TotalVitality)
                {
                    vitalityHealth += part;
                }
            }
        }

        if (health <= 0 || vitalityHealth <= 0)
        {
            return 1;
        }

        return (health - (vitalityHealth * (1 - (limit / vitality)))) / health;
    }

    /// <summary>
    /// Gets the average equipment factor of the slots of the attacker's set, see the remarks of the class.
    /// </summary>
    private float GetEquipmentFactor(byte classLine, byte defenderLine, float stage, bool isPhysical, IInventoryStorage inventory, IInventoryStorage? defenderInventory)
    {
        if (!this._sets.TryGetValue(classLine, out var sets)
            || FindSet(sets, inventory) is not { } set)
        {
            return 1;
        }

        if (classLine == defenderLine
            && (GetWeaponGroup(sets, inventory) is not { } weaponGroup
                || GetWeaponGroup(sets, defenderInventory) is not { } defenderWeaponGroup
                || weaponGroup == defenderWeaponGroup))
        {
            return 1;
        }

        var model = set.Model;
        var sum = 0f;
        for (var i = 0; i < model.SlotCount; i++)
        {
            if (model.GetPieceLevel(inventory, i) is { } level
                && set.Levels.Contains(level)
                && this._equipmentMatchups.TryGetValue((classLine, defenderLine, level, model.EquipmentGroup), out var points))
            {
                sum += Interpolate(points, stage, isPhysical);
            }
            else
            {
                sum += 1;
            }
        }

        return sum / model.SlotCount;
    }

    /// <summary>
    /// The profiles which describe one set at different item levels.
    /// </summary>
    /// <param name="model">The first profile of the set.</param>
    private sealed class EquipmentSet(PvpEquipmentProfile model)
    {
        /// <summary>
        /// Gets the first profile of the set, which defines its pieces and weapon.
        /// </summary>
        public PvpEquipmentProfile Model { get; } = model;

        /// <summary>
        /// Gets the item levels for which the set has a profile.
        /// </summary>
        public HashSet<byte> Levels { get; } = [];
    }
}
