// <copyright file="OfflineLevelingConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Offline;

/// <summary>
/// The configuration of the <see cref="PlugIns.ChatCommands.OfflineLevelingChatCommandPlugIn"/>.
/// </summary>
public class OfflineLevelingConfiguration
{
    /// <summary>
    /// Gets or sets the path of the directory where the offline leveling sessions are saved, so that they go on after a restart.
    /// </summary>
    /// <remarks>
    /// It's next to the files of the Olympiad by default, because this folder is kept over updates.
    /// </remarks>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.OfflineLevelingConfiguration_DirectoryPath_Name), Description = nameof(PlugInResources.OfflineLevelingConfiguration_DirectoryPath_Description))]
    public string DirectoryPath { get; set; } = "Olympiad";
}
