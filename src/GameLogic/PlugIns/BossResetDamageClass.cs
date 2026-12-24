// <copyright file="BossResetDamageClass.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// A damage factor of a character class against the bosses of the <see cref="BossResetDamageConfiguration"/>.
/// </summary>
public class BossResetDamageClass
{
    /// <summary>
    /// Gets or sets the number of the character class.
    /// </summary>
    [Display(Name = "Character class number")]
    public byte ClassNumber { get; set; }

    /// <summary>
    /// Gets or sets the factor of the damage which a player of the class deals to a boss.
    /// </summary>
    [Display(Name = "Damage factor")]
    public float DamageFactor { get; set; } = 1;

    /// <inheritdoc />
    public override string ToString() => $"Class {this.ClassNumber}: x{this.DamageFactor}";
}
