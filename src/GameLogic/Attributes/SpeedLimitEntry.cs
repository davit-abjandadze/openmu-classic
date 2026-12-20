// <copyright file="SpeedLimitEntry.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Attributes;

/// <summary>
/// The speed limit of a character class for its attack speed or its magic speed.
/// </summary>
/// <remarks>
/// The speed by agility is everything which doesn't come from <see cref="Stats.AttackSpeedAny"/>.
/// It counts fully up to <see cref="FullAgilitySpeed"/>, above it only with <see cref="AgilitySpeedFactor"/>, up to
/// <see cref="AgilitySpeedMaximum"/>. The speed of the weapon, the gloves, the item options (times <see cref="OptionFactor"/>)
/// and the magic effects (times <see cref="EffectFactor"/>) comes on top, up to <see cref="Maximum"/>.
/// The <see cref="ResetBonus"/> adds to the speed and to the maximum.
/// </remarks>
public class SpeedLimitEntry
{
    /// <summary>
    /// Gets or sets the number of the character class.
    /// </summary>
    [Display(Name = "Character class", Description = "The number of the character class.")]
    public byte CharacterClass { get; set; }

    /// <summary>
    /// Gets or sets the limited speed.
    /// </summary>
    [Display(Name = "Speed", Description = "The limited speed: the attack speed or the magic speed.")]
    public SpeedLimitTarget Speed { get; set; }

    /// <summary>
    /// Gets or sets the highest speed of the class.
    /// </summary>
    [Display(Name = "Maximum", Description = "The highest speed of the class. The limit of the attribute definition must not be lower.")]
    public float Maximum { get; set; } = 200;

    /// <summary>
    /// Gets or sets the speed by agility which counts fully.
    /// </summary>
    [Display(Name = "Full agility speed", Description = "The speed by agility counts fully up to this value.")]
    public float FullAgilitySpeed { get; set; } = 200;

    /// <summary>
    /// Gets or sets the factor of the speed by agility above <see cref="FullAgilitySpeed"/>.
    /// </summary>
    [Display(Name = "Agility speed factor", Description = "The factor of the speed by agility above the full agility speed.")]
    public float AgilitySpeedFactor { get; set; }

    /// <summary>
    /// Gets or sets the highest speed by agility.
    /// </summary>
    [Display(Name = "Agility speed maximum", Description = "The highest speed by agility, so that the items always add speed.")]
    public float AgilitySpeedMaximum { get; set; } = 200;

    /// <summary>
    /// Gets or sets the factor of the speed of item options.
    /// </summary>
    [Display(Name = "Option factor", Description = "The factor of the speed of item options, like the excellent option or the Dinorant. The weapon and the gloves count fully.")]
    public float OptionFactor { get; set; } = 1;

    /// <summary>
    /// Gets or sets the speed which the class gets by resets, between <see cref="SpeedLimitConfiguration.ResetBonusStartResets"/>
    /// and <see cref="SpeedLimitConfiguration.ResetBonusEndResets"/>. It raises the <see cref="Maximum"/> by the same amount.
    /// </summary>
    [Display(Name = "Reset bonus", Description = "The speed which the class gets by resets, growing linearly between the reset bonus start and end resets. It raises the maximum by the same amount, so the items keep their share.")]
    public float ResetBonus { get; set; }

    /// <summary>
    /// Gets or sets the factor of the speed of magic effects.
    /// </summary>
    [Display(Name = "Effect factor", Description = "The factor of the speed of magic effects, like the Ale.")]
    public float EffectFactor { get; set; } = 1;
}
