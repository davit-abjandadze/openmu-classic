// <copyright file="BossResetDamageBoss.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// A boss of the <see cref="BossResetDamageConfiguration"/>.
/// </summary>
public class BossResetDamageBoss
{
    /// <summary>
    /// Gets or sets the number of the monster definition.
    /// </summary>
    [Display(Name = "Monster number")]
    public short MonsterNumber { get; set; }

    /// <summary>
    /// Gets or sets the number of the map, on which the monster is a boss; <c>null</c> for every map.
    /// </summary>
    [Display(Name = "Map number", Description = "The map on which the monster counts as boss. Empty for every map.")]
    public short? MapNumber { get; set; }

    /// <inheritdoc />
    public override string ToString() => this.MapNumber is { } map ? $"Monster {this.MonsterNumber} on map {map}" : $"Monster {this.MonsterNumber}";
}
