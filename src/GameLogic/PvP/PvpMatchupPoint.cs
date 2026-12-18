// <copyright file="PvpMatchupPoint.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

/// <summary>
/// An additional damage multiplier for one direction of a class matchup at a given stage.
/// </summary>
public class PvpMatchupPoint : PvpClassBalancePoint
{
    /// <summary>
    /// Gets or sets the first class number of the defender's class line.
    /// </summary>
    [Display(Name = "Defender class")]
    public byte DefenderClass { get; set; }

    /// <summary>
    /// Gets or sets the shared equipment level for a point in the equipment table.
    /// Legacy points without a level apply only when a single equipment level is configured.
    /// </summary>
    [Display(Name = "Item level (equipment table only)")]
    public byte? ItemLevel { get; set; }

    /// <summary>
    /// Gets or sets the <see cref="PvpEquipmentProfile.EquipmentGroup"/> of a point in the equipment table.
    /// </summary>
    [Display(Name = "Equipment group (equipment table only)")]
    public byte EquipmentGroup { get; set; }
}
