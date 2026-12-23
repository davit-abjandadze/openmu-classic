// <copyright file="OfflineStoreConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Offline;

/// <summary>
/// The configuration of the <see cref="OfflineStorePlugIn"/>.
/// </summary>
public class OfflineStoreConfiguration
{
    /// <summary>
    /// Gets or sets how long a store stays open without its owner. <see cref="TimeSpan.Zero"/> means unlimited.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.OfflineStoreConfiguration_MaximumDuration_Name), Description = nameof(PlugInResources.OfflineStoreConfiguration_MaximumDuration_Description))]
    public TimeSpan MaximumDuration { get; set; } = TimeSpan.FromDays(3);

    /// <summary>
    /// Gets or sets the path of the directory where the open stores are saved, so that they open again after a restart.
    /// </summary>
    /// <remarks>
    /// It's next to the files of the Olympiad by default, because this folder is kept over updates.
    /// </remarks>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.OfflineStoreConfiguration_DirectoryPath_Name), Description = nameof(PlugInResources.OfflineStoreConfiguration_DirectoryPath_Description))]
    public string DirectoryPath { get; set; } = "Olympiad";
}
