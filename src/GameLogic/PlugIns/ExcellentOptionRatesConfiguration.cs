// <copyright file="ExcellentOptionRatesConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// The configuration of the <see cref="ExcellentOptionRatesPlugIn"/>. The chances are in percent and may have decimals, e.g. 0.5.
/// The default values are the ones of the item exchange.
/// </summary>
public class ExcellentOptionRatesConfiguration
{
    /// <summary>
    /// Gets or sets the chance in percent of two excellent options, when the item didn't get three.
    /// </summary>
    [Display(Name = "Chance of two excellent options (%)")]
    public double TwoOptionsChance { get; set; } = 25;

    /// <summary>
    /// Gets or sets the chance in percent of three excellent options.
    /// </summary>
    [Display(Name = "Chance of three excellent options (%)")]
    public double ThreeOptionsChance { get; set; } = 5;

    /// <summary>
    /// Gets or sets the chance in percent of the luck option.
    /// </summary>
    [Display(Name = "Chance of luck (%)")]
    public double LuckChance { get; set; } = 50;
}
