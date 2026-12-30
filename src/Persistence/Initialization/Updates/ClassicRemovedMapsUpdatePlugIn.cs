// <copyright file="ClassicRemovedMapsUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Deactivates the maps which the classic server doesn't offer, although they belong to Season 1 (Aida and the Crywolf Fortress),
/// in an existing classic (Season 1 content) database.
/// </summary>
/// <remarks>
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicRemovedMapsUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicRemovedMapsUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("3B8E5C21-7F04-4A9D-9E6B-1C2D8F7A4B55")]
public class ClassicRemovedMapsUpdatePlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug in name.
    /// </summary>
    internal const string PlugInName = "Classic: remove the Crywolf Fortress";

    /// <summary>
    /// The plug in description.
    /// </summary>
    internal const string PlugInDescription = "Deactivates the map Crywolf Fortress, so that it is neither listed in the warp window nor reachable by a gate. The materials of the Fenrir only drop in the Crywolf Fortress. Only applies to the classic (Season 1 content) data.";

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
    /// Version 2 also deactivates the Crywolf Fortress, which was reachable by the warp window and through the Valley of Loren.
    /// Version 1 deactivated Aida, which <see cref="ClassicAidaUpdatePlugIn"/> opens again.
    /// </remarks>
    public override int Version => 2;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 11, 19, 18, 00, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    public override DateTime UpdatedAt => new(2026, 12, 27, 19, 00, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            ClassicContentRestriction.DeactivateRemovedMaps(gameConfiguration);
        }

        return ValueTask.CompletedTask;
    }
}
