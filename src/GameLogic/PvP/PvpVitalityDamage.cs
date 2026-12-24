// <copyright file="PvpVitalityDamage.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

/// <summary>
/// The additional damage which players of a class line with a lot of vitality take from other players,
/// see <see cref="PvpClassBalanceConfiguration.VitalityDamages"/>.
/// </summary>
public class PvpVitalityDamage
{
    /// <summary>
    /// Gets or sets the number of the first class of the class line, e.g. 4 for the Dark Knight line.
    /// </summary>
    [Display(Name = "Character class", Description = "The number of the first class of the class line, e.g. 4 for the Dark Knight line.")]
    public byte CharacterClass { get; set; }

    /// <summary>
    /// Gets or sets the exponent: the player takes the damage times (health / health with the vitality limited to the
    /// <see cref="PvpClassBalanceConfiguration.PotionVitalityShare"/>) to the power of this value.
    /// </summary>
    /// <remarks>
    /// With 0, the health of the vitality above the share counts fully. With 1, it doesn't help against players at all.
    /// </remarks>
    [Display(Name = "Exponent", Description = "The player takes the damage times (health / health with the vitality limited to the potion vitality share) to the power of this value from other players. 0 keeps the damage, with 1 the vitality above the share doesn't help against players.")]
    public float Exponent { get; set; }
}
