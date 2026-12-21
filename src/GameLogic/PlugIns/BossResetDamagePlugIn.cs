// <copyright file="BossResetDamagePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using System.Threading;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Reduces the damage which players with resets deal to bosses, and limits the damage of one hit,
/// so that a character with many resets can't kill a boss within seconds while characters with few resets still can kill it at all.
/// </summary>
/// <remarks>
/// The boss keeps the same health and defense for everyone, and the factor applies to each hit of each player by
/// the player's own resets, after the defense of the boss. The limit applies after the factor, to every player alike, to one hit
/// and to all hits of one use of an area skill on the same boss together (e.g. the arrows of Multi-Shot), see <see cref="StartSkillUse"/>. So players with different resets can fight the same boss,
/// and a player with more resets still kills it faster, only not by as much.
/// The resets count, not the level, because the level starts again after each reset.
/// </remarks>
[PlugIn]
[Display(Name = "Boss damage by resets", Description = "Reduces the damage which players with resets deal to the configured bosses, by factors of their reset count, and limits the damage of one hit, so that characters with many resets can't kill a boss within seconds.")]
[Guid("A3E6C1D2-4B57-4F09-8C3A-6E1D2B9F7A40")]
public class BossResetDamagePlugIn : IFeaturePlugIn, ISupportCustomConfiguration<BossResetDamageConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <summary>
    /// The skill use of the hits which are calculated in the current asynchronous flow, see <see cref="EnterSkillUse"/>.
    /// </summary>
    private static readonly AsyncLocal<BossSkillUse?> CurrentSkillUse = new();

    private BossResetDamageConfiguration? _configuration;

    private HashSet<(short Monster, short? Map)> _bosses = [];

    private BossResetDamageStep[] _steps = [];

    private int _maxDamage;

    /// <inheritdoc />
    public BossResetDamageConfiguration? Configuration
    {
        get
        {
            return this._configuration;
        }

        set
        {
            this._configuration = value;
            this._bosses = (value?.Bosses ?? []).Where(b => b is not null).Select(b => (b.MonsterNumber, b.MapNumber)).ToHashSet();
            this._steps = (value?.Steps ?? []).Where(s => s is not null).OrderBy(s => s.Resets).ToArray();
            this._maxDamage = value?.MaxDamage ?? 0;
        }
    }

    /// <summary>
    /// Starts a use of a skill which may hit the same boss several times, e.g. Multi-Shot.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <returns>The skill use, which limits the damage of all its hits on a boss together; <c>null</c>, if there's no limit.</returns>
    public static BossSkillUse? StartSkillUse(Player attacker)
        => attacker.GameContext.FeaturePlugIns.GetPlugIn<BossResetDamagePlugIn>() is { _maxDamage: > 0 } plugIn
            ? new BossSkillUse(plugIn._maxDamage)
            : null;

    /// <summary>
    /// Makes the hits which are calculated in the current asynchronous method and the methods it calls count for the skill use.
    /// </summary>
    /// <remarks>
    /// It's a value of the execution context, so it ends when the asynchronous method which calls this returns.
    /// </remarks>
    /// <param name="skillUse">The skill use; <c>null</c> doesn't change anything.</param>
    public static void EnterSkillUse(BossSkillUse? skillUse)
    {
        if (skillUse is not null)
        {
            CurrentSkillUse.Value = skillUse;
        }
    }

    /// <summary>
    /// Gets the damage which the attacker deals to the defender with one hit.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <param name="defender">The defender.</param>
    /// <param name="damage">The damage of the hit, after the defense of the defender.</param>
    /// <returns>The damage; unchanged, if the plugin isn't active or the defender isn't one of its bosses.</returns>
    public static int GetDamage(Player attacker, IAttackable defender, int damage)
    {
        if (defender is not Monster monster
            || attacker.GameContext.FeaturePlugIns.GetPlugIn<BossResetDamagePlugIn>() is not { } plugIn
            || !plugIn.IsBoss(monster.Definition.Number, monster.CurrentMap.Definition.Number))
        {
            return damage;
        }

        damage = plugIn.GetDamage(damage, attacker.Attributes?[Stats.Resets] ?? 0);
        return CurrentSkillUse.Value is { } skillUse && damage > 0 ? skillUse.Take(monster.Id, damage) : damage;
    }

    /// <summary>
    /// Gets the damage of one hit to a boss by a player with the reset count: times the factor of the resets, at least 1,
    /// and at most the maximum damage.
    /// </summary>
    /// <param name="damage">The damage of the hit, after the defense of the boss.</param>
    /// <param name="resets">The reset count of the attacking player.</param>
    /// <returns>The damage.</returns>
    public int GetDamage(int damage, float resets)
    {
        if (damage <= 0)
        {
            return damage;
        }

        if (this.GetDamageFactor(resets) is var factor and not 1)
        {
            damage = Math.Max(1, (int)(damage * factor));
        }

        return this._maxDamage > 0 ? Math.Min(damage, this._maxDamage) : damage;
    }

    /// <summary>
    /// Determines whether the monster is one of the configured bosses on the map.
    /// </summary>
    /// <param name="monsterNumber">The number of the monster definition.</param>
    /// <param name="mapNumber">The number of the map.</param>
    /// <returns><c>true</c>, if it's a configured boss.</returns>
    public bool IsBoss(short monsterNumber, short mapNumber)
        => this._bosses.Contains((monsterNumber, mapNumber)) || this._bosses.Contains((monsterNumber, null));

    /// <summary>
    /// Gets the damage factor at the reset count, linearly between the configured steps.
    /// </summary>
    /// <param name="resets">The reset count of the attacking player.</param>
    /// <returns>The damage factor.</returns>
    public float GetDamageFactor(float resets)
    {
        var steps = this._steps;
        if (steps.Length == 0)
        {
            return 1;
        }

        if (resets <= steps[0].Resets)
        {
            return steps[0].DamageFactor;
        }

        for (var i = 1; i < steps.Length; i++)
        {
            if (resets <= steps[i].Resets)
            {
                var (lower, upper) = (steps[i - 1], steps[i]);
                var share = (resets - lower.Resets) / (upper.Resets - lower.Resets);
                return lower.DamageFactor + ((upper.DamageFactor - lower.DamageFactor) * share);
            }
        }

        return steps[^1].DamageFactor;
    }

    /// <inheritdoc />
    public object CreateDefaultConfig() => new BossResetDamageConfiguration();
}
