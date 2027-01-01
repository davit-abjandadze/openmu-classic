// <copyright file="PveBuffConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// The configuration of the <see cref="PveBuffPlugIn"/>.
/// </summary>
public class PveBuffConfiguration
{
    /// <summary>
    /// Gets or sets the factor of the damage which a player with the buff deals to monsters and bosses, e.g. 2 for 100% more.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.PveBuffConfiguration_DealtDamageFactor_Name), Description = nameof(PlugInResources.PveBuffConfiguration_DealtDamageFactor_Description))]
    public float DealtDamageFactor { get; set; } = 2.0f;

    /// <summary>
    /// Gets or sets the factor of the damage which a player with the buff takes from monsters and bosses, e.g. 0.8 for 20% less.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.PveBuffConfiguration_TakenDamageFactor_Name), Description = nameof(PlugInResources.PveBuffConfiguration_TakenDamageFactor_Description))]
    public float TakenDamageFactor { get; set; } = 0.8f;

    /// <summary>
    /// Gets or sets the factor of the defense of a player with the buff against monsters and bosses, e.g. 2 for 100% more.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.PveBuffConfiguration_DefenseFactor_Name), Description = nameof(PlugInResources.PveBuffConfiguration_DefenseFactor_Description))]
    public float DefenseFactor { get; set; } = 2.0f;
}
