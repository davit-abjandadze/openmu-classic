// <copyright file="ClassicChaosCastleUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Activates the Chaos Castle of an existing classic (Season 1 content) database: six free tiers by level,
/// three times a day, entered by /joincc once per day (see <see cref="ClassicEvents"/>).
/// </summary>
/// <remarks>
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicChaosCastleUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicChaosCastleUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("D9982C9E-0B9B-4C28-B15C-A6F14A7461B3")]
public class ClassicChaosCastleUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string Name => MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicChaosCastleUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicChaosCastleUpdatePlugIn_Description;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 13, 0, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    /// <remarks>
    /// Version 2 removes the ancient items from the rewards.
    /// </remarks>
    public override int Version => 2;

    /// <inheritdoc />
    public override DateTime UpdatedAt => new(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    public override IEnumerable<UpdateDependency> DependsOn => [new UpdateDependency(typeof(ClassicInstancedEventsUpdatePlugIn).GUID)];

    /// <inheritdoc />
    protected override async ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration, int? installedVersion)
    {
        if (installedVersion is null)
        {
            await this.ApplyAsync(context, gameConfiguration).ConfigureAwait(false);
        }
        else if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            // Keep the owner's timetable and level ranges when upgrading from version 1.
            await ClassicEvents.RemoveChaosCastleAncientRewardsAsync(context, gameConfiguration).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    protected override async ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (!ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            return;
        }

        ClassicEvents.ApplyToChaosCastle(gameConfiguration);
        await ClassicEvents.RemoveChaosCastleAncientRewardsAsync(context, gameConfiguration).ConfigureAwait(false);
        ClassicEvents.ApplyToChaosCastleStartPlugIn(gameConfiguration, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        ClassicEvents.AddEntryDayAttributes(context, gameConfiguration);
    }
}
