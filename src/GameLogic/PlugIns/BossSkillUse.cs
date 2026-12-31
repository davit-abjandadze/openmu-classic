// <copyright file="BossSkillUse.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// The damage which one use of a skill deals to each boss, so that all hits of the skill use together,
/// e.g. the arrows of Multi-Shot, deal at most the maximum damage of the <see cref="BossResetDamagePlugIn"/> to a boss,
/// and so that the arrows after the first one deal only a part of their damage.
/// </summary>
public sealed class BossSkillUse
{
    private readonly int _maxDamage;

    private readonly float _furtherHitFactor;

    private readonly Dictionary<ushort, (int Damage, int OwnDamage)> _damageByBoss = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="BossSkillUse"/> class.
    /// </summary>
    /// <param name="maxDamage">The most damage which the skill use deals to one boss; 0 for no limit.</param>
    /// <param name="furtherHitFactor">The damage factor of each hit after the first one on the same boss.</param>
    public BossSkillUse(int maxDamage, float furtherHitFactor = 1)
    {
        this._maxDamage = maxDamage;
        this._furtherHitFactor = furtherHitFactor;
    }

    /// <summary>
    /// Gets the damage of the next hit of the skill use on the boss: times the factor, if it's not
    /// the first one which deals damage, and at most what's left of the maximum damage.
    /// </summary>
    /// <param name="bossId">The id of the boss.</param>
    /// <param name="damage">The damage of the hit.</param>
    /// <returns>The damage which the hit deals.</returns>
    public int Take(ushort bossId, int damage) => this.Take(bossId, damage, damage).Damage;

    /// <summary>
    /// Gets the damage of the next hit of the skill use on the boss like <see cref="Take(ushort, int)"/>, and what it would be without a bonus.
    /// </summary>
    /// <remarks>
    /// The limit is counted for both, so that a bonus never costs its owner a part of the own damage: when the bonus of the first hits
    /// already uses up the limit, a later hit deals nothing anymore, but its own damage still counts.
    /// </remarks>
    /// <param name="bossId">The id of the boss.</param>
    /// <param name="damage">The damage of the hit.</param>
    /// <param name="ownDamage">The damage of the hit without the bonus.</param>
    /// <returns>The damage which the hit deals, and the damage which it would deal without the bonus.</returns>
    public (int Damage, int OwnDamage) Take(ushort bossId, int damage, int ownDamage)
    {
        // The hits of a skill use may land later and concurrently, see DeferredHitScheduler.
        lock (this._damageByBoss)
        {
            var isFurtherHit = this._damageByBoss.TryGetValue(bossId, out var dealt);
            var result = (Damage: this.GetAllowed(damage, dealt.Damage, isFurtherHit), OwnDamage: this.GetAllowed(ownDamage, dealt.OwnDamage, isFurtherHit));
            this._damageByBoss[bossId] = (dealt.Damage + result.Damage, dealt.OwnDamage + result.OwnDamage);
            return result;
        }
    }

    private int GetAllowed(int damage, int dealt, bool isFurtherHit)
    {
        if (isFurtherHit && this._furtherHitFactor is not 1 && damage > 0)
        {
            damage = Math.Max(1, (int)(damage * this._furtherHitFactor));
        }

        return this._maxDamage > 0 ? Math.Clamp(damage, 0, Math.Max(0, this._maxDamage - dealt)) : damage;
    }
}
