// <copyright file="CharacterNotificationsConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.CharacterNotifications;

using System.ComponentModel.DataAnnotations;
using MUnique.OpenMU.GameLogic.Properties;

/// <summary>
/// The configuration of the <see cref="CharacterNotificationsPlugIn"/>.
/// </summary>
public class CharacterNotificationsConfiguration
{
    /// <summary>
    /// Gets or sets the path of the directory where the characters in the game are saved, so that the server knows after a restart who was there.
    /// </summary>
    /// <remarks>
    /// It's next to the files of the Olympiad by default, because this folder is kept over updates.
    /// </remarks>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.CharacterNotificationsConfiguration_DirectoryPath_Name), Description = nameof(PlugInResources.CharacterNotificationsConfiguration_DirectoryPath_Description))]
    public string DirectoryPath { get; set; } = "Olympiad";

    /// <summary>
    /// Gets or sets the minutes after a restart in which a character has to be back in the game.
    /// </summary>
    [Range(1, 60)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.CharacterNotificationsConfiguration_ReturnMinutes_Name), Description = nameof(PlugInResources.CharacterNotificationsConfiguration_ReturnMinutes_Description))]
    public int ReturnMinutes { get; set; } = 5;

    /// <summary>
    /// Gets or sets the minutes in which only the first death of a character is reported.
    /// </summary>
    [Range(0, 1440)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.CharacterNotificationsConfiguration_MinutesBetweenDeaths_Name), Description = nameof(PlugInResources.CharacterNotificationsConfiguration_MinutesBetweenDeaths_Description))]
    public int MinutesBetweenDeaths { get; set; } = 5;
}
