// <copyright file="PvpRepeatedHitFactors.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

/// <summary>
/// The damage factors of the hits which one use of an area skill lands on the same player, in the order they land.
/// </summary>
/// <remarks>
/// Some area skills fire several projectiles, which usually cover a distant opponent with one projectile only,
/// but a near opponent with several. The factors keep the damage of such a skill against a near player
/// close to the damage against a distant one. Hits on monsters and the first hit on each player keep their damage.
/// The extra projectiles of a weapon (<see cref="Attributes.Stats.SkillExtraProjectiles"/>) overlap the center lane,
/// so as many additional hits get the first factor.
/// </remarks>
public class PvpRepeatedHitFactors
{
    /// <summary>
    /// Gets or sets the number of the skill.
    /// </summary>
    [Display(Name = "Skill number")]
    public short SkillNumber { get; set; }

    /// <summary>
    /// Gets or sets the number of the first class of the attacker's class line (e.g. 0 for the Dark Wizard line)
    /// to which the factors apply; <c>null</c> for all classes. An entry for the class line takes precedence.
    /// </summary>
    [Display(Name = "Character class", Description = "The number of the first class of the attacker's class line (e.g. 0 for the Dark Wizard line), or empty for all classes. An entry for the class line takes precedence over one for all classes.")]
    public byte? CharacterClass { get; set; }

    /// <summary>
    /// Gets or sets the factors of the hits on the same player, from the first hit on.
    /// Hits beyond the last factor get the last factor.
    /// </summary>
    [Display(Name = "Factors", Description = "The damage factors of the first, second, third ... hit of one skill use on the same player. Hits beyond the last factor get the last factor.")]
    public IList<float> Factors { get; set; } = new List<float>();
}
