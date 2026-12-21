// <copyright file="BossResetDamageStep.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// A damage factor at a reset count.
/// </summary>
public class BossResetDamageStep
{
    /// <summary>
    /// Gets or sets the reset count.
    /// </summary>
    [Display(Name = "Resets")]
    public int Resets { get; set; }

    /// <summary>
    /// Gets or sets the factor of the damage which a player with <see cref="Resets"/> deals to a boss.
    /// </summary>
    [Display(Name = "Damage factor")]
    public float DamageFactor { get; set; } = 1;

    /// <inheritdoc />
    public override string ToString() => $"{this.Resets} resets: x{this.DamageFactor}";
}
