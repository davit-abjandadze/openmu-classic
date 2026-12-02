// <copyright file="ClassicRemovedContentLeftoversUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Removes leftovers of removed content from an existing classic (Season 1 content) database, which caused warnings at each start:
/// the configurations of two classic updates which don't exist anymore, and the active Raklion event, whose maps are removed.
/// </summary>
/// <remarks>
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicRemovedContentLeftoversUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicRemovedContentLeftoversUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("5D2B8E61-3F4A-4C97-A1E8-9B6C0D7F3A25")]
public class ClassicRemovedContentLeftoversUpdatePlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug in name.
    /// </summary>
    internal const string PlugInName = "Classic: leftovers of removed content";

    /// <summary>
    /// The plug in description.
    /// </summary>
    internal const string PlugInDescription = "Deactivates the Raklion event, whose maps are removed, and deletes the configurations of the removed updates 'Classic: self-only buffs' and 'Classic: entrances into the Arena pens'. Only applies to the classic (Season 1 content) data.";

    /// <summary>
    /// The type ids of the removed classic updates: the self-only buffs (replaced by the party buffs update)
    /// and the entrances into the Arena pens (reverted). Their configurations are logged as unknown plugin types at each start.
    /// </summary>
    internal static readonly IReadOnlyCollection<Guid> RemovedUpdatePlugInIds =
    [
        new("418A1E15-DE9D-455E-B1C5-D8F62C61DCFB"),
        new("6B0E2D47-91C3-4A8F-B5D2-3E7C1F9A0B64"),
    ];

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 03, 12, 00, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override async ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (!ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            return;
        }

        ClassicPlugInDefaults.DeactivateRaklion(gameConfiguration);
        foreach (var removed in gameConfiguration.PlugInConfigurations.Where(c => RemovedUpdatePlugInIds.Contains(c.TypeId)).ToList())
        {
            gameConfiguration.PlugInConfigurations.Remove(removed);
            await context.DeleteAsync(removed).ConfigureAwait(false);
        }
    }
}
