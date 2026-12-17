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
}
