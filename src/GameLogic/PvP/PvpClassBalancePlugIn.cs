// <copyright file="PvpClassBalancePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Multiplies the damage which players deal to other players by factors of their class, opponent and stage
/// (level and resets). The damage against monsters stays as it is.
/// </summary>
/// <remarks>
/// The classes grow differently with their level, resets and the items they can get,
/// so one set of attribute values can't balance them at every stage of the game.
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.PvpClassBalancePlugIn_Name), Description = nameof(PlugInResources.PvpClassBalancePlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("5C0A3E71-2B6D-4F18-9A4E-7D3B1C8F6E25")]
public class PvpClassBalancePlugIn : IFeaturePlugIn, ISupportCustomConfiguration<PvpClassBalanceConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    private PvpClassBalanceConfiguration? _configuration;

    private IReadOnlyDictionary<byte, PvpClassBalancePoint[]> _pointsByClass = new Dictionary<byte, PvpClassBalancePoint[]>();
    private IReadOnlyDictionary<(byte Attacker, byte Defender), PvpMatchupPoint[]> _matchups = new Dictionary<(byte, byte), PvpMatchupPoint[]>();
    private IReadOnlyDictionary<(byte Attacker, byte Defender, byte Level, byte Group), PvpMatchupPoint[]> _equipmentMatchups = new Dictionary<(byte, byte, byte, byte), PvpMatchupPoint[]>();
    private IReadOnlyDictionary<(byte Class, byte Level), PvpEquipmentProfile[]> _profiles = new Dictionary<(byte, byte), PvpEquipmentProfile[]>();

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
            this._profiles = (value?.EquipmentProfiles ?? [])
                .GroupBy(profile => (profile.CharacterClass, profile.ItemLevel))
                .ToDictionary(group => group.Key, group => group.ToArray());
            var levels = this._profiles.Keys.Select(key => key.Level).Distinct().ToArray();
            this._equipmentMatchups = (value?.EquipmentMatchups ?? [])
                .Where(point => point.ItemLevel.HasValue || levels.Length == 1)
                .GroupBy(point => (point.CharacterClass, point.DefenderClass, point.ItemLevel ?? levels[0], point.EquipmentGroup))
                .ToDictionary(group => group.Key, group => group.OrderBy(point => point.Stage).ToArray());
        }
    }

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
        return plugIn.GetDamageFactor(GetClassLine(characterClass.Number), stage, isPhysical, defenderClass is null ? null : GetClassLine(defenderClass.Number), attacker.Inventory, defender?.Inventory);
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
    /// Calculates the PvP factor with the current equipment of both players.
    /// </summary>
    /// <param name="classLine">The attacker's class line.</param>
    /// <param name="stage">The attacker's stage.</param>
    /// <param name="isPhysical">Whether the attack deals physical damage.</param>
    /// <param name="defenderLine">The defender's class line.</param>
    /// <param name="attackerInventory">The attacker's inventory.</param>
    /// <param name="defenderInventory">The defender's inventory.</param>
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

        if (defenderLine is { } opponent && this._equipmentMatchups.Count > 0
            && attackerInventory?.GetItem(InventoryConstants.ArmorSlot) is { Level: var level }
            && defenderInventory?.GetItem(InventoryConstants.ArmorSlot)?.Level == level
            && this.FindProfile(classLine, level, attackerInventory) is { } attackerProfile
            && this.FindProfile(opponent, level, defenderInventory) is { } defenderProfile
            && attackerProfile != defenderProfile
            && attackerProfile.EquipmentGroup == defenderProfile.EquipmentGroup
            && this._equipmentMatchups.TryGetValue((classLine, opponent, level, attackerProfile.EquipmentGroup), out var equipment))
        {
            factor *= Interpolate(equipment, stage, isPhysical);
        }

        return factor;
    }

    /// <inheritdoc />
    public object CreateDefaultConfig()
    {
        return new PvpClassBalanceConfiguration();
    }

    private static Dictionary<(byte Attacker, byte Defender), PvpMatchupPoint[]> GroupMatchups(IEnumerable<PvpMatchupPoint> points)
        => points.GroupBy(point => (point.CharacterClass, point.DefenderClass))
            .ToDictionary(group => group.Key, group => group.OrderBy(point => point.Stage).ToArray());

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

    private PvpEquipmentProfile? FindProfile(byte classLine, byte level, IInventoryStorage inventory)
    {
        if (this._profiles.TryGetValue((classLine, level), out var profiles))
        {
            foreach (var profile in profiles)
            {
                if (profile.Matches(inventory))
                {
                    return profile;
                }
            }
        }

        return null;
    }
}
