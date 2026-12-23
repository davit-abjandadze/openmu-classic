// <copyright file="TradeLogConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.TradeLog;

/// <summary>
/// Configuration for the <see cref="TradeLogPlugIn"/>.
/// </summary>
public class TradeLogConfiguration
{
    /// <summary>
    /// Gets or sets the directory of the files. A relative path is relative to the working directory of the server process.
    /// The default is the directory of the server logs, because the admin panel shows the files of it.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.TradeLogConfiguration_DirectoryPath_Name), Description = nameof(PlugInResources.TradeLogConfiguration_DirectoryPath_Description))]
    public string DirectoryPath { get; set; } = "logs";

    /// <summary>
    /// Gets or sets the number of days for which the files are kept.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.TradeLogConfiguration_DaysToKeep_Name), Description = nameof(PlugInResources.TradeLogConfiguration_DaysToKeep_Description))]
    [Range(1, 3650)]
    public int DaysToKeep { get; set; } = 90;

    /// <summary>
    /// Gets or sets the maximum size of all files together in megabytes. The oldest files are deleted when it's exceeded.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.TradeLogConfiguration_MaximumSizeInMegabytes_Name), Description = nameof(PlugInResources.TradeLogConfiguration_MaximumSizeInMegabytes_Description))]
    [Range(1, 100_000)]
    public int MaximumSizeInMegabytes { get; set; } = 200;
}
