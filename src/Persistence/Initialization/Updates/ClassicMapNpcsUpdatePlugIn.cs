// <copyright file="ClassicMapNpcsUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Places Lahap next to the Safety Guardians of Devias and Noria, and a Safety Guardian, Potion Girl Amy and Lahap
/// in the Lost Tower, Atlans and Tarkan, Marlon in Devias, and Thompson the Merchant in Devias and Noria
/// in an existing classic (Season 1 content) database, see <see cref="ClassicMapNpcs"/>.
/// </summary>
/// <remarks>
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// Version 2 adds the NPCs of Tarkan, version 3 Marlon in Devias, version 4 Thompson in Devias and Noria.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicMapNpcsUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicMapNpcsUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("BBC73A04-9E58-42B8-A2EC-D330D98492F9")]
public class ClassicMapNpcsUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string Name => Properties.PlugInResources.ClassicMapNpcsUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => Properties.PlugInResources.ClassicMapNpcsUpdatePlugIn_Description;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 8, 12, 00, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    public override int Version => 4;

    /// <inheritdoc />
    public override DateTime UpdatedAt => new(2026, 12, 17, 16, 00, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            ClassicMapNpcs.Apply(context, gameConfiguration);
        }

        return ValueTask.CompletedTask;
    }
}
