// <copyright file="SpeedLimitConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Attributes;

using MUnique.OpenMU.DataModel.Composition;

/// <summary>
/// The configuration of the <see cref="SpeedLimitPlugIn"/>.
/// </summary>
public class SpeedLimitConfiguration
{
    /// <summary>
    /// Gets or sets the limit of the speed by agility before the class limits open.
    /// </summary>
    [Display(Name = "Previous limit", Description = "The limit of the speed by agility up to the opening start resets. The speed of the weapon, the gloves, the item options and the magic effects (times their effect factor) comes on top of it.")]
    public float PreviousLimit { get; set; } = 200;

    /// <summary>
    /// Gets or sets the reset count up to which the <see cref="PreviousLimit"/> applies.
    /// </summary>
    [Display(Name = "Opening start resets", Description = "Up to this reset count, the previous limit applies.")]
    public int OpeningStartResets { get; set; }

    /// <summary>
    /// Gets or sets the reset count from which the limits of the classes apply fully.
    /// </summary>
    [Display(Name = "Opening end resets", Description = "From this reset count on, the limits of the classes apply fully. In between, the speed moves linearly from the previous limit to the limit of the class.")]
    public int OpeningEndResets { get; set; }

    /// <summary>
    /// Gets or sets the reset count from which the <see cref="SpeedLimitEntry.ResetBonus"/> starts to grow.
    /// </summary>
    [Display(Name = "Reset bonus start resets", Description = "From this reset count on, the reset bonus of the classes grows linearly.")]
    public int ResetBonusStartResets { get; set; }

    /// <summary>
    /// Gets or sets the reset count at which the <see cref="SpeedLimitEntry.ResetBonus"/> is complete.
    /// </summary>
    [Display(Name = "Reset bonus end resets", Description = "At this reset count, the classes have their full reset bonus.")]
    public int ResetBonusEndResets { get; set; }

    /// <summary>
    /// Gets or sets the limits of the classes. Unlisted classes and speeds keep the limit of their attribute definition.
    /// </summary>
    [Display(Name = "Entries", Description = "The limits of the classes. Unlisted classes and speeds keep the limit of their attribute definition.")]
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<SpeedLimitEntry> Entries { get; set; } = [];

    /// <summary>
    /// Calculates the limited speed.
    /// </summary>
    /// <param name="entry">The limit of the class.</param>
    /// <param name="speed">The parts of the unlimited speed.</param>
    /// <param name="resets">The reset count of the character.</param>
    /// <returns>The limited speed.</returns>
    public float Calculate(SpeedLimitEntry entry, SpeedParts speed, float resets)
    {
        var agilitySpeed = speed.Total - speed.Any;
        var optionSpeed = speed.Any - speed.Weapon - speed.Gloves - speed.Effects;
        var effectSpeed = speed.Effects * entry.EffectFactor;
        var previous = Math.Min(this.PreviousLimit, agilitySpeed) + speed.Weapon + speed.Gloves + optionSpeed + effectSpeed;
        var opening = this.GetOpening(resets);
        if (opening <= 0)
        {
            return previous;
        }

        if (agilitySpeed > entry.FullAgilitySpeed)
        {
            agilitySpeed = Math.Min(entry.AgilitySpeedMaximum, entry.FullAgilitySpeed + (entry.AgilitySpeedFactor * (agilitySpeed - entry.FullAgilitySpeed)));
        }

        var resetBonus = entry.ResetBonus * GetShare(resets, this.ResetBonusStartResets, this.ResetBonusEndResets);
        var limited = Math.Min(entry.Maximum + resetBonus, agilitySpeed + speed.Weapon + speed.Gloves + (optionSpeed * entry.OptionFactor) + effectSpeed + resetBonus);
        return previous + (opening * (limited - previous));
    }

    /// <summary>
    /// Gets how far the limits of the classes are open at a reset count: 0 up to <see cref="OpeningStartResets"/>, 1 from <see cref="OpeningEndResets"/> on.
    /// </summary>
    /// <param name="resets">The reset count.</param>
    /// <returns>The opening between 0 and 1.</returns>
    public float GetOpening(float resets) => GetShare(resets, this.OpeningStartResets, this.OpeningEndResets);

    /// <summary>
    /// Gets the share of the <see cref="SpeedLimitEntry.ResetBonus"/> at a reset count: 0 up to <see cref="ResetBonusStartResets"/>, 1 from <see cref="ResetBonusEndResets"/> on.
    /// </summary>
    /// <param name="resets">The reset count.</param>
    /// <returns>The share between 0 and 1.</returns>
    public float GetResetBonusShare(float resets) => GetShare(resets, this.ResetBonusStartResets, this.ResetBonusEndResets);

    private static float GetShare(float resets, int start, int end)
    {
        if (resets >= end)
        {
            return 1;
        }

        if (resets <= start)
        {
            return 0;
        }

        return (resets - start) / (end - start);
    }
}
