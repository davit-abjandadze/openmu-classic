// <copyright file="ClassicEventAccountsPerIpUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Activates the <see cref="GameLogic.MiniGames.EventAccountsPerIpPlugIn"/> on an existing classic (Season 1 content) database,
/// so that one IP address has <see cref="ClassicPlugInDefaults.EventEntriesPerIpAndDay"/> entries per day into each of the Devil Square, the Blood Castle
/// and the Chaos Castle, and at most <see cref="ClassicPlugInDefaults.MaximumAccountsPerIpInEvents"/> of its accounts takes part in the same Team vs Team.
/// </summary>
/// <remarks>
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicEventAccountsPerIpUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicEventAccountsPerIpUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("D4F9493B-09C1-46B5-BC66-0A34888E1857")]
public class ClassicEventAccountsPerIpUpdatePlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug in name.
    /// </summary>
    internal const string PlugInName = "Classic: event entries per IP address";

    /// <summary>
    /// The plug in description.
    /// </summary>
    internal const string PlugInDescription = "Limits the entries into events by IP address, over all game servers: only one account of an IP address takes part in the same Team vs Team; the Devil Square, the Blood Castle and the Chaos Castle can be entered without a limit. The limits can be changed in the plugin configuration. Only applies to the classic (Season 1 content) data.";

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    /// <remarks>
    /// Version 2: the Devil Square, the Blood Castle and the Chaos Castle are limited to a number of entries per IP address and day,
    /// instead of one account per IP address and one entry per account and day.
    /// There were 4 entries; since <see cref="ClassicHourlyEventsUpdatePlugIn"/>, there is no limit anymore.
    /// </remarks>
    public override int Version => 2;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 11, 26, 0, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    public override DateTime UpdatedAt => new(2026, 12, 27, 20, 30, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            ClassicPlugInDefaults.ActivateEventAccountsPerIp(gameConfiguration, context, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
            ClassicEvents.RemoveEntryLimitFromAnnouncements(gameConfiguration);
        }

        return ValueTask.CompletedTask;
    }
}
