// <copyright file="PvpClassBalancePoint.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

/// <summary>
/// The damage factors of a class at a stage of the game.
/// </summary>
public class PvpClassBalancePoint
{
    /// <summary>
    /// Gets or sets the number of the first class of the class line, e.g. 0 for the Dark Wizard, Soul Master and Grand Master.
    /// </summary>
    [Display(Name = "Class", Description = "The number of the first class of the class line: 0 = wizards, 4 = knights, 8 = elves, 12 = magic gladiators, 16 = dark lords, 20 = summoners, 24 = rage fighters.")]
    public byte CharacterClass { get; set; }

    /// <summary>
    /// Gets or sets the stage: the level plus <see cref="PvpClassBalanceConfiguration.LevelsPerReset"/> times the resets.
    /// </summary>
    [Display(Name = "Stage", Description = "The level plus the levels per reset times the resets.")]
    public int Stage { get; set; }

    /// <summary>
    /// Gets or sets the factor of the physical damage which the class deals to other players.
    /// </summary>
    [Display(Name = "Physical damage factor")]
    public float PhysicalDamageFactor { get; set; } = 1;

    /// <summary>
    /// Gets or sets the factor of the wizardry and curse damage which the class deals to other players.
    /// </summary>
    [Display(Name = "Wizardry damage factor")]
    public float WizardryDamageFactor { get; set; } = 1;
}
