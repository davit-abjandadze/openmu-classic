// <copyright file="MonsterDamageByClassPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Changes the damage which the players of a character class deal to ordinary monsters, by factors of their reset count. For example, a class which is
/// balanced by its own factors against players, but hits monsters for much less than the other classes, deals more to them.
/// </summary>
/// <remarks>
/// The factor applies to every hit after the defense of the monster, with and without a skill. It doesn't apply to players,
/// to the summoned monsters of players, to objects like the gate of the Blood Castle, to poison, which takes a share of the health,
/// and to the bosses of the <see cref="BossResetDamagePlugIn"/>, which have their own rules and factors.
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.MonsterDamageByClassPlugIn_Name), Description = nameof(PlugInResources.MonsterDamageByClassPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("C1B7D0A4-3E96-4C58-9A2F-5D8E60F3B714")]
public class MonsterDamageByClassPlugIn : IFeaturePlugIn, ISupportCustomConfiguration<MonsterDamageByClassConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    private MonsterDamageByClassConfiguration? _configuration;

    private Dictionary<byte, BossResetDamageStep[]> _steps = [];

    /// <inheritdoc />
    public MonsterDamageByClassConfiguration? Configuration
    {
        get => this._configuration;
        set
        {
            this._configuration = value;
            this._steps = (value?.Classes ?? []).Where(c => c is not null).GroupBy(c => c.ClassNumber).ToDictionary(
                g => g.Key,
                g => g.OrderBy(c => c.Resets).Select(c => new BossResetDamageStep { Resets = c.Resets, DamageFactor = Math.Max(0, c.DamageFactor) }).ToArray());
        }
    }

    /// <summary>
    /// Gets the damage which the attacker deals to the defender with one hit.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <param name="defender">The defender.</param>
    /// <param name="damage">The damage of the hit, after the defense of the defender.</param>
    /// <returns>
    /// The damage; unchanged, if the plugin isn't active, the class of the attacker isn't listed, or the defender isn't an ordinary monster.
    /// </returns>
    public static int GetDamage(Player attacker, IAttackable defender, int damage)
    {
        if (damage <= 0
            || defender is not Monster { SummonedBy: null }
            || attacker.SelectedCharacter?.CharacterClass is not { } characterClass
            || attacker.GameContext.FeaturePlugIns.GetPlugIn<MonsterDamageByClassPlugIn>() is not { } plugIn
            || !plugIn._steps.TryGetValue(characterClass.Number, out var steps)
            || BossResetDamagePlugIn.IsActiveBoss(attacker, defender))
        {
            return damage;
        }

        return Math.Max(1, (int)(damage * BossResetDamagePlugIn.GetDamageFactor(steps, attacker.Attributes?[Stats.Resets] ?? 0)));
    }

    /// <inheritdoc />
    public object CreateDefaultConfig() => new MonsterDamageByClassConfiguration();
}
