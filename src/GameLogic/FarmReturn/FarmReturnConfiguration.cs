// <copyright file="FarmReturnConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.FarmReturn;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// The configuration of the <see cref="FarmReturnPlugIn"/>.
/// </summary>
public class FarmReturnConfiguration
{
    /// <summary>
    /// Gets or sets the path of the directory where the places are saved.
    /// </summary>
    /// <remarks>
    /// It's next to the files of the Olympiad by default, because this folder is kept over updates.
    /// </remarks>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.FarmReturnConfiguration_DirectoryPath_Name), Description = nameof(PlugInResources.FarmReturnConfiguration_DirectoryPath_Description))]
    public string DirectoryPath { get; set; } = "Olympiad";

    /// <summary>
    /// Gets or sets the number of places which can be saved for each character.
    /// </summary>
    [Range(0, 20)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.FarmReturnConfiguration_MaximumPlaces_Name), Description = nameof(PlugInResources.FarmReturnConfiguration_MaximumPlaces_Description))]
    public int MaximumPlaces { get; set; } = 5;

    /// <summary>
    /// Gets or sets the number of returns which an account can try out before it has to unlock them.
    /// </summary>
    [Range(0, 1000)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.FarmReturnConfiguration_FreeReturns_Name), Description = nameof(PlugInResources.FarmReturnConfiguration_FreeReturns_Description))]
    public int FreeReturns { get; set; } = 3;

    /// <summary>
    /// Gets or sets the seconds between a death and the automatic return.
    /// </summary>
    [Range(5, 3600)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.FarmReturnConfiguration_SecondsBeforeReturn_Name), Description = nameof(PlugInResources.FarmReturnConfiguration_SecondsBeforeReturn_Description))]
    public int SecondsBeforeReturn { get; set; } = 10;

    /// <summary>
    /// Gets or sets the seconds in which a character can't go back after it was killed by another player.
    /// </summary>
    [Range(5, 3600)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.FarmReturnConfiguration_SecondsAfterPlayerKill_Name), Description = nameof(PlugInResources.FarmReturnConfiguration_SecondsAfterPlayerKill_Description))]
    public int SecondsAfterPlayerKill { get; set; } = 60;

    /// <summary>
    /// Gets or sets the number of automatic returns of a character within one hour.
    /// </summary>
    [Range(0, 60)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.FarmReturnConfiguration_AutomaticReturnsPerHour_Name), Description = nameof(PlugInResources.FarmReturnConfiguration_AutomaticReturnsPerHour_Description))]
    public int AutomaticReturnsPerHour { get; set; } = 3;

    /// <summary>
    /// Gets or sets the minimum distance to the place where a boss appears.
    /// </summary>
    [Range(0, 255)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.FarmReturnConfiguration_MinimumBossDistance_Name), Description = nameof(PlugInResources.FarmReturnConfiguration_MinimumBossDistance_Description))]
    public int MinimumBossDistance { get; set; } = 20;

    /// <summary>
    /// Gets or sets a value indicating whether players who get no messages in Telegram are told about them after a death.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.FarmReturnConfiguration_ShowHint_Name), Description = nameof(PlugInResources.FarmReturnConfiguration_ShowHint_Description))]
    public bool ShowHint { get; set; }
}
