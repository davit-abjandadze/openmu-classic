// <copyright file="BossResetDamageConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// The configuration of the <see cref="BossResetDamagePlugIn"/>.
/// </summary>
public class BossResetDamageConfiguration
{
    /// <summary>
    /// Gets or sets the bosses which take less damage from players with resets.
    /// </summary>
    [Display(Name = "Bosses", Description = "The monsters which take less damage from players with resets, each on its map or on every map.")]
    public ICollection<BossResetDamageBoss> Bosses { get; set; } = new List<BossResetDamageBoss>();

    /// <summary>
    /// Gets or sets the damage factors by the resets of the attacking player. Between two steps, the factor changes linearly;
    /// below the first step it's the factor of the first step, above the last step the factor of the last step.
    /// Without steps, the damage isn't changed.
    /// </summary>
    [Display(Name = "Damage factors by resets", Description = "The factor of the damage which a player with the resets deals to the bosses. Between two steps the factor changes linearly; below the first and above the last step it's the factor of the nearest step.")]
    public ICollection<BossResetDamageStep> Steps { get; set; } = new List<BossResetDamageStep>();

    /// <summary>
    /// Gets or sets the most damage which one hit of a player deals to the bosses, after the factor by the resets.
    /// 0 means no limit.
    /// </summary>
    [Display(Name = "Maximum damage per hit", Description = "The most damage which one hit of a player deals to the bosses, after the factor by resets, whatever the resets of the player. 0 for no limit.")]
    public int MaxDamage { get; set; }
}
