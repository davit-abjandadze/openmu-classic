// <copyright file="MiniGameStartConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;

using MUnique.OpenMU.Interfaces;

/// <summary>
/// The minimal minigame start configuration.
/// </summary>
public abstract class MiniGameStartConfiguration : PeriodicTaskConfiguration
{
    /// <summary>
    /// Gets or sets the entrance opened message.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MiniGameStartConfiguration_EntranceOpenedMessage_Name), Order = 100)]
    public LocalizedString EntranceOpenedMessage { get; set; }

    /// <summary>
    /// Gets or sets the entrance closed message.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MiniGameStartConfiguration_EntranceClosedMessage_Name), Order = 101)]
    public LocalizedString EntranceClosedMessage { get; set; }

    /// <summary>
    /// Gets or sets the times before a start, at which the <see cref="UpcomingMessage"/> is announced.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.InstancedMiniGameStartConfiguration_AnnouncementLeadTimes_Caption), Order = 102)]
    public IList<TimeSpan> AnnouncementLeadTimes { get; set; } = new List<TimeSpan>();

    /// <summary>
    /// Gets or sets the message which is announced before a start. The placeholder {0} is the number of minutes until the start.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.InstancedMiniGameStartConfiguration_UpcomingMessage_Caption), Order = 103)]
    public LocalizedString UpcomingMessage { get; set; }
}
