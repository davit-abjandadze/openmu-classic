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

    private float _minimumDamageShare;

    private float _furtherArrowFactor = 1;

    private int _maxPoisonDamage;

    private Dictionary<byte, float> _classFactors = [];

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
            this._minimumDamageShare = Math.Clamp(value?.MinimumDamageShare ?? 0, 0, 1);
            this._furtherArrowFactor = Math.Clamp(value?.FurtherArrowFactor ?? 1, 0, 1);
            this._maxPoisonDamage = Math.Max(0, value?.MaxPoisonDamage ?? 0);
            this._classFactors = (value?.ClassFactors ?? []).Where(c => c is not null).GroupBy(c => c.ClassNumber).ToDictionary(g => g.Key, g => Math.Max(0, g.Last().DamageFactor));
        }
    }

    /// <summary>
    /// Starts a use of a skill which may hit the same boss several times, e.g. Multi-Shot.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <param name="skill">The used skill. The factor of further arrows applies only if it shoots several projectiles.</param>
    /// <returns>
    /// The skill use, which limits the damage of all its hits on a boss together and reduces the damage of further arrows;
    /// <c>null</c>, if neither applies.
    /// </returns>
    public static BossSkillUse? StartSkillUse(Player attacker, Skill? skill = null)
    {
        if (attacker.GameContext.FeaturePlugIns.GetPlugIn<BossResetDamagePlugIn>() is not { } plugIn)
        {
            return null;
        }

        var factor = skill?.AreaSkillSettings is { UseFrustumFilter: true, ProjectileCount: > 1 } ? plugIn._furtherArrowFactor : 1;
        return plugIn._maxDamage > 0 || factor is not 1
            ? new BossSkillUse(plugIn._maxDamage, factor)
            : null;
    }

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
        => GetDamage(attacker, defender, damage, damage).Damage;

    /// <summary>
    /// Gets the damage which the attacker deals to the defender with one hit, and the part of it which counts for the drop.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <param name="defender">The defender.</param>
    /// <param name="damage">The damage of the hit, after the defense of the defender.</param>
    /// <param name="ownDamage">The same damage without the bonus of the <see cref="PveBuffPlugIn"/>.</param>
    /// <returns>
    /// The damage, and the damage which the hit would deal without the bonus; both unchanged, if the plugin isn't active
    /// or the defender isn't one of its bosses.
    /// </returns>
    public static (int Damage, int OwnDamage) GetDamage(Player attacker, IAttackable defender, int damage, int ownDamage)
    {
        if (defender is not Monster monster
            || attacker.GameContext.FeaturePlugIns.GetPlugIn<BossResetDamagePlugIn>() is not { } plugIn
            || !plugIn.IsBoss(monster.Definition.Number, monster.CurrentMap.Definition.Number))
        {
            return (damage, ownDamage);
        }

        var classFactor = attacker.SelectedCharacter?.CharacterClass is { } characterClass ? plugIn._classFactors.GetValueOrDefault(characterClass.Number, 1) : 1;
        var resets = attacker.Attributes?[Stats.Resets] ?? 0;
        damage = plugIn.GetDamage(damage, resets, classFactor);
        ownDamage = plugIn.GetDamage(ownDamage, resets, classFactor);
        return CurrentSkillUse.Value is { } skillUse && damage > 0 ? skillUse.Take(monster.Id, damage, ownDamage) : (damage, ownDamage);
    }

    /// <summary>
    /// Determines whether the target of the attacker is a boss of the active plugin.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <param name="target">The target.</param>
    /// <returns><c>true</c>, if the plugin is active and the target is one of its bosses.</returns>
    public static bool IsActiveBoss(Player attacker, IAttackable target)
        => target is Monster { CurrentMap: { } map } monster
            && attacker.GameContext.FeaturePlugIns.GetPlugIn<BossResetDamagePlugIn>() is { } plugIn
            && plugIn.IsBoss(monster.Definition.Number, map.Definition.Number);

    /// <summary>
    /// Gets the damage which the poison of the attacker deals to the monster at once.
    /// </summary>
    /// <param name="attacker">The attacker who poisoned the monster.</param>
    /// <param name="monster">The poisoned monster.</param>
    /// <param name="damage">The damage of the poison, a share of the current health.</param>
    /// <returns>The damage; unchanged, if there's no limit, the monster isn't a boss or it wasn't poisoned by a player.</returns>
    public static uint GetPoisonDamage(IAttacker attacker, Monster monster, uint damage)
        => (attacker as Player ?? (attacker as IPlayerSurrogate)?.Owner) is { } player
            && player.GameContext.FeaturePlugIns.GetPlugIn<BossResetDamagePlugIn>() is { _maxPoisonDamage: > 0 } plugIn
            && plugIn.IsBoss(monster.Definition.Number, monster.CurrentMap.Definition.Number)
                ? Math.Min(damage, (uint)plugIn._maxPoisonDamage)
                : damage;

    /// <summary>
    /// Gets the share of the damage before the defense which a hit of the player on the defender keeps at least, whatever its defense.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <param name="defender">The defender.</param>
    /// <returns>The share; 0, if the plugin isn't active or the defender isn't one of its bosses.</returns>
    public static float GetMinimumDamageShare(Player attacker, IAttackable defender)
        => defender is Monster monster
            && attacker.GameContext.FeaturePlugIns.GetPlugIn<BossResetDamagePlugIn>() is { _minimumDamageShare: > 0 } plugIn
            && plugIn.IsBoss(monster.Definition.Number, monster.CurrentMap.Definition.Number)
                ? plugIn._minimumDamageShare
                : 0;

    /// <summary>
    /// Gets the damage of one hit to a boss by a player with the reset count: times the factor of the resets, at least 1,
    /// and at most the maximum damage.
    /// </summary>
    /// <param name="damage">The damage of the hit, after the defense of the boss.</param>
    /// <param name="resets">The reset count of the attacking player.</param>
    /// <param name="classFactor">The factor of the character class of the attacking player.</param>
    /// <returns>The damage.</returns>
    public int GetDamage(int damage, float resets, float classFactor = 1)
    {
        if (damage <= 0)
        {
            return damage;
        }

        if (this.GetDamageFactor(resets) * classFactor is var factor and not 1)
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
    public float GetDamageFactor(float resets) => GetDamageFactor(this._steps, resets);

    /// <summary>
    /// Gets the damage factor at the reset count: linearly between the steps, and the one of the nearest step outside of them.
    /// </summary>
    /// <param name="steps">The steps, sorted by their resets.</param>
    /// <param name="resets">The reset count of the attacking player.</param>
    /// <returns>The damage factor; 1 without steps.</returns>
    internal static float GetDamageFactor(BossResetDamageStep[] steps, float resets)
    {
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
