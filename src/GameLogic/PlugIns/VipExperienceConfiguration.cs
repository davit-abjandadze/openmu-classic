// <copyright file="VipExperienceConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// The configuration of the <see cref="VipExperiencePlugIn"/>.
/// </summary>
public class VipExperienceConfiguration
{
    /// <summary>
    /// Gets or sets the multiplier of the experience of a VIP account.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.VipExperienceConfiguration_Multiplier_Name), Description = nameof(PlugInResources.VipExperienceConfiguration_Multiplier_Description))]
    public float Multiplier { get; set; } = 1.5f;
}
