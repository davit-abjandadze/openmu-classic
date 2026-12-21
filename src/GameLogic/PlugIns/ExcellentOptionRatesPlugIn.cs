// <copyright file="ExcellentOptionRatesPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Sets the chances of the excellent options and of the luck of the excellent items which drop from monsters
/// and item boxes (e.g. the Box of Kundun), in the same way as the item exchange does: three options with
/// <see cref="ExcellentOptionRatesConfiguration.ThreeOptionsChance"/>, otherwise two options with
/// <see cref="ExcellentOptionRatesConfiguration.TwoOptionsChance"/>, otherwise one option.
/// </summary>
/// <remarks>
/// A drop group which overrides the excellent option chance or count keeps its own values.
/// </remarks>
[PlugIn]
[Display(Name = "Excellent option rates of drops", Description = "Sets the chances of two and three excellent options and of luck of the excellent items which drop from monsters and item boxes (e.g. the Box of Kundun), like the item exchange: three options with the three options chance, otherwise two options with the two options chance, otherwise one. Drop groups which override the excellent option chance or count keep their values.")]
[Guid("7793FC27-6773-4725-870B-1FB8E843100A")]
public class ExcellentOptionRatesPlugIn : IFeaturePlugIn, ISupportCustomConfiguration<ExcellentOptionRatesConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <summary>
    /// Gets or sets the configuration.
    /// </summary>
    public ExcellentOptionRatesConfiguration? Configuration { get; set; }

    /// <summary>
    /// Gets the configuration of the active plugin of the game context.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <returns>The configuration, or <c>null</c>, if the plugin isn't active.</returns>
    public static ExcellentOptionRatesConfiguration? GetConfiguration(IGameContext gameContext)
        => gameContext.FeaturePlugIns.GetPlugIn<ExcellentOptionRatesPlugIn>()?.Configuration;

    /// <inheritdoc />
    public object CreateDefaultConfig() => new ExcellentOptionRatesConfiguration();
}
