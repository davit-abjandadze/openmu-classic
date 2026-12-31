// <copyright file="PeriodicInvasionConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents;

using System.ComponentModel.DataAnnotations;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;
using MUnique.OpenMU.GameLogic.Properties;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Configuration data for a periodic invasion event.
/// Responsible only for describing the shape of the configuration (SRP).
/// Default values live in <see cref="InvasionConfigurationDefaults"/>.
/// </summary>
public class PeriodicInvasionConfiguration : PeriodicTaskConfiguration
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PeriodicInvasionConfiguration"/> class.
    /// </summary>
    public PeriodicInvasionConfiguration()
    {
        this.StartMessage = "Invasion has started!";
        this.EndMessage = "Invasion has ended!";
    }

    /// <summary>
    /// Gets or sets a value indicating whether all mobs should spawn on a single map,
    /// determined from the first mob's <see cref="InvasionSpawnConfiguration.MapIds"/>.
    /// When <c>true</c>, every mob in the invasion is placed on the same randomly-selected map
    /// rather than distributing across maps per their individual configurations.
    /// </summary>
    [Display(Name = nameof(PlugInResources.PeriodicInvasionConfiguration_ForceSingleMap_Name), Order = 100, ResourceType = typeof(PlugInResources))]
    public bool ForceSingleMap { get; set; }

    /// <summary>
    /// Gets or sets the monster spawns for this invasion.
    /// </summary>
    [Display(Name = nameof(PlugInResources.PeriodicInvasionConfiguration_Mobs_Name), Order = 101, ResourceType = typeof(PlugInResources))]
    public IList<InvasionSpawnConfiguration> Mobs { get; set; } = [];

    /// <summary>
    /// Gets or sets the times before a start, at which the <see cref="UpcomingMessage"/> is announced.
    /// </summary>
    [Display(Name = nameof(PlugInResources.InstancedMiniGameStartConfiguration_AnnouncementLeadTimes_Caption), Order = 102, ResourceType = typeof(PlugInResources))]
    public IList<TimeSpan> AnnouncementLeadTimes { get; set; } = [];

    /// <summary>
    /// Gets or sets the message which is announced before a start. The placeholder {0} is the number of minutes until the start.
    /// </summary>
    [Display(Name = nameof(PlugInResources.InstancedMiniGameStartConfiguration_UpcomingMessage_Caption), Order = 103, ResourceType = typeof(PlugInResources))]
    public LocalizedString UpcomingMessage { get; set; }

    /// <summary>
    /// Gets or sets the interval in which the <see cref="ReminderMessage"/> is announced while the invasion is running.
    /// With <see cref="TimeSpan.Zero"/>, there are no reminders.
    /// </summary>
    [Display(Name = nameof(PlugInResources.PeriodicInvasionConfiguration_ReminderInterval_Name), Description = nameof(PlugInResources.PeriodicInvasionConfiguration_ReminderInterval_Description), Order = 104, ResourceType = typeof(PlugInResources))]
    public TimeSpan ReminderInterval { get; set; }

    /// <summary>
    /// Gets or sets the message which reminds of the running invasion. It has the placeholders of the start message, {mapName} and {endTime},
    /// and {remaining} for the maps with the number of the living monsters.
    /// It isn't sent anymore when none of them is left.
    /// </summary>
    [Display(Name = nameof(PlugInResources.PeriodicInvasionConfiguration_ReminderMessage_Name), Description = nameof(PlugInResources.PeriodicInvasionConfiguration_ReminderMessage_Description), Order = 105, ResourceType = typeof(PlugInResources))]
    public LocalizedString ReminderMessage { get; set; }
}