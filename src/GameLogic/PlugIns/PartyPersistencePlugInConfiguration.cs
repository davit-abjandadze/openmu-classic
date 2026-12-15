// <copyright file="PartyPersistencePlugInConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// Configuration for the <see cref="PartyPersistencePlugIn"/>.
/// </summary>
public class PartyPersistencePlugInConfiguration
{
    /// <summary>
    /// Gets or sets the directory in which the parties of each game server are saved.
    /// A relative path is relative to the working directory of the server process.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.PartyPersistencePlugInConfiguration_DirectoryPath_Name), Description = nameof(PlugInResources.PartyPersistencePlugInConfiguration_DirectoryPath_Description))]
    public string DirectoryPath { get; set; } = "Parties";

    /// <summary>
    /// Gets or sets the interval in which the parties are saved.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.PartyPersistencePlugInConfiguration_Interval_Name), Description = nameof(PlugInResources.PartyPersistencePlugInConfiguration_Interval_Description))]
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets or sets the maximum time between the last save and the start of the game server,
    /// for which the saved parties are restored. Older parties are discarded.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.PartyPersistencePlugInConfiguration_MaximumDowntime_Name), Description = nameof(PlugInResources.PartyPersistencePlugInConfiguration_MaximumDowntime_Description))]
    public TimeSpan MaximumDowntime { get; set; } = TimeSpan.FromDays(1);
}
