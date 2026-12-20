// <copyright file="PvpClassBalanceConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using MUnique.OpenMU.DataModel.Composition;

/// <summary>
/// The configuration of the <see cref="PvpClassBalancePlugIn"/>.
/// </summary>
public class PvpClassBalanceConfiguration
{
    /// <summary>
    /// Gets or sets the levels which one reset counts as, for the <see cref="PvpClassBalancePoint.Stage"/>.
    /// </summary>
    [Display(Name = "Levels per reset", Description = "The stage of a character is its level plus this value times its resets.")]
    public int LevelsPerReset { get; set; } = 100;

    /// <summary>
    /// Gets or sets the points of the balance. Between two points of a class, the factors are interpolated by the stage.
    /// </summary>
    [Display(Name = "Points", Description = "The damage factors of a class at a stage. Between two points of a class, the factors are interpolated; below the first and above the last point, the factors of that point apply.")]
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<PvpClassBalancePoint> Points { get; set; } = [];

    /// <summary>
    /// Gets or sets optional factors applied on top of the attacker's class factors against specific defenders.
    /// </summary>
    [Display(Name = "Matchups", Description = "Additional multipliers for damage from Class to Defender class. Unlisted matchups keep their class factors.")]
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<PvpMatchupPoint> Matchups { get; set; } = [];

    /// <summary>
    /// Gets or sets the excellent equipment sets, each at the item levels which have their own equipment factors.
    /// </summary>
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<PvpEquipmentProfile> EquipmentProfiles { get; set; } = [];

    /// <summary>
    /// Gets or sets extra factors for an attacker who wears pieces of one of the <see cref="EquipmentProfiles"/>.
    /// Each piece counts with the factor of its item level, see <see cref="PvpClassBalancePlugIn"/>.
    /// </summary>
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<PvpMatchupPoint> EquipmentMatchups { get; set; } = [];

    /// <summary>
    /// Gets or sets the highest share of all stat points which counts as vitality for the health which potions recover
    /// while a player fights against players. 0 switches this limit off.
    /// </summary>
    /// <remarks>
    /// A potion recovers a percentage of the maximum health, so without this limit vitality pays twice:
    /// a vitality build has more health and recovers more of it with each potion.
    /// The vitality above the share still adds its health, but no recovery.
    /// </remarks>
    [Display(Name = "Potion vitality share", Description = "While a player fights against players, health potions recover as if the vitality were at most this share of all stat points (e.g. 0.09). The vitality above it still adds health. 0 switches the limit off.")]
    public float PotionVitalityShare { get; set; }

    /// <summary>
    /// Gets or sets how long after the last attack of another player the <see cref="PotionVitalityShare"/> applies.
    /// </summary>
    [Display(Name = "Potion limit duration", Description = "How long after the last attack of another player the potion vitality share applies.")]
    public TimeSpan PotionLimitDuration { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets or sets the damage factors of repeated hits which one use of an area skill lands on the same player.
    /// Skills which aren't listed keep their full damage for every hit.
    /// </summary>
    [Display(Name = "Repeated hits", Description = "Damage factors of the hits which one use of a skill lands on the same player, e.g. several arrows of Multi-Shot on a near opponent. Unlisted skills keep their full damage.")]
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<PvpRepeatedHitFactors> RepeatedHits { get; set; } = [];
}
