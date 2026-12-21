// <copyright file="BossSkillUse.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// The damage which one use of a skill deals to each boss, so that all hits of the skill use together,
/// e.g. the arrows of Multi-Shot, deal at most the maximum damage of the <see cref="BossResetDamagePlugIn"/> to a boss.
/// </summary>
public sealed class BossSkillUse
{
    private readonly int _maxDamage;

    private readonly Dictionary<ushort, int> _damageByBoss = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="BossSkillUse"/> class.
    /// </summary>
    /// <param name="maxDamage">The most damage which the skill use deals to one boss.</param>
    public BossSkillUse(int maxDamage)
    {
        this._maxDamage = maxDamage;
    }

    /// <summary>
    /// Gets the damage of the next hit of the skill use on the boss: at most what's left of the maximum damage.
    /// </summary>
    /// <param name="bossId">The id of the boss.</param>
    /// <param name="damage">The damage of the hit.</param>
    /// <returns>The damage which the hit deals.</returns>
    public int Take(ushort bossId, int damage)
    {
        // The hits of a skill use may land later and concurrently, see DeferredHitScheduler.
        lock (this._damageByBoss)
        {
            var dealt = this._damageByBoss.GetValueOrDefault(bossId);
            var allowed = Math.Clamp(damage, 0, Math.Max(0, this._maxDamage - dealt));
            this._damageByBoss[bossId] = dealt + allowed;
            return allowed;
        }
    }
}
