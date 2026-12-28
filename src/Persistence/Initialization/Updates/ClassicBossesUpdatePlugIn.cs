// <copyright file="ClassicBossesUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Changes the field bosses of an existing classic (Season 1 content) database: they always drop a Box of Kundun
/// and silver medals, and respawn after a fixed delay, see <see cref="ClassicBosses"/>.
/// </summary>
/// <remarks>
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicBossesUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicBossesUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("B0550E1A-7D2C-4E6F-9A31-5C8E2F4D7B21")]
public class ClassicBossesUpdatePlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug in name.
    /// </summary>
    internal const string PlugInName = "Classic: Boss drops and respawn";

    /// <summary>
    /// The plug in description.
    /// </summary>
    internal const string PlugInDescription = "Hydra (Atlans) and Balrog (Lost Tower) drop a Box of Kundun +3 and respawn after 70 minutes, Zaikan and Death Beam Knight (Tarkan) a Box of Kundun +4 and respawn after 120 minutes, Dark Phoenix (Icarus) and Hell Maine (spawned in the Arena) a Box of Kundun +5 and respawn after 240 minutes. The bosses also drop two silver medals, the Dark Phoenix and Hell Maine six. Only applies to the classic (Season 1 content) data.";

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 11, 20, 18, 00, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    /// <remarks>
    /// Version 2 adds Hell Maine, which spawns in the Arena.
    /// Version 3 lets the Dark Phoenix and Hell Maine drop the Box of Kundun +4 instead of the held back +5, and six silver medals instead of three.
    /// Version 4 lets the Dark Phoenix and Hell Maine drop the Box of Kundun +5 again.
    /// Version 5 lets the Hydra and the Balrog drop two silver medals instead of one.
    /// </remarks>
    public override int Version => 5;

    /// <inheritdoc />
    public override DateTime UpdatedAt => new(2026, 12, 27, 12, 00, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration, int? installedVersion)
    {
        if (installedVersion is null or < 4)
        {
            return this.ApplyAsync(context, gameConfiguration);
        }

        // The strength and the respawn delay of the existing bosses can be customized in the admin panel.
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            ClassicBosses.ApplyDrops(context, gameConfiguration);
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            ClassicBosses.Apply(context, gameConfiguration);
        }

        return ValueTask.CompletedTask;
    }
}
