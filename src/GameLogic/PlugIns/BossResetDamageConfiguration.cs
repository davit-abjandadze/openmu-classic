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
    /// Gets or sets the most damage which one hit of a player deals to a boss, after the factor by the resets.
    /// All hits of one use of an area skill on the same boss together (e.g. the arrows of Multi-Shot) deal at most this damage, too.
    /// 0 means no limit.
    /// </summary>
    [Display(Name = "Maximum damage per hit", Description = "The most damage which one hit of a player deals to a boss, after the factor by resets, whatever the resets of the player. All hits of one use of an area skill on the same boss (e.g. the arrows of Multi-Shot) together deal at most this damage, too. 0 for no limit.")]
    public int MaxDamage { get; set; }

    /// <summary>
    /// Gets or sets the share of the damage before the defense which every hit of a player on a boss keeps at least, from 0 to 1.
    /// So the high defense of a boss can't absorb the whole hit of a player with few resets. 0 means that the defense isn't limited.
    /// </summary>
    [Display(Name = "Minimum share of the damage", Description = "The share of the damage before the defense which every hit of a player on a boss keeps at least, from 0 to 1, e.g. 0.25. So the high defense of the boss can't absorb the whole hit. 0 to always subtract the whole defense.")]
    public float MinimumDamageShare { get; set; }

    /// <summary>
    /// Gets or sets the damage factor of each further arrow of one skill use on the same boss, after the first arrow which hits it.
    /// It applies to the skills which shoot several projectiles (Triple Shot and Multi-Shot). 1 means that every arrow deals its full damage.
    /// </summary>
    [Display(Name = "Factor of further arrows", Description = "The damage factor of each further arrow of one Triple Shot or Multi-Shot on the same boss, after the first arrow which hits it, e.g. 0.4. 1 for the full damage of every arrow.")]
    public float FurtherArrowFactor { get; set; } = 1;

    /// <summary>
    /// Gets or sets the most damage which a poison effect of a player (Poison, Decay) deals to a boss at once.
    /// The poison takes a share of the current health, which is far more than any hit on a boss with millions of health. 0 means no limit.
    /// </summary>
    [Display(Name = "Maximum poison damage", Description = "The most damage which the poison of a player (Poison, Decay) deals to a boss at once, every 3 seconds. Without a limit it's 3% of the current health of the boss. 0 for no limit.")]
    public int MaxPoisonDamage { get; set; }

    /// <summary>
    /// Gets or sets the damage factors of character classes. The hits of a class without an entry aren't changed.
    /// The factor applies before the <see cref="MaxDamage"/>, so a hit still never deals more than that. It doesn't apply to poison.
    /// </summary>
    [Display(Name = "Damage factors by class", Description = "The factor of the damage which players of a character class deal to the bosses, before the maximum damage per hit. Classes without an entry deal their normal damage.")]
    public ICollection<BossResetDamageClass> ClassFactors { get; set; } = new List<BossResetDamageClass>();
}
