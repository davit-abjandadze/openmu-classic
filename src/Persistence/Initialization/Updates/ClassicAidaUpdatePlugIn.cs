// <copyright file="ClassicAidaUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Opens the map Aida in an existing classic (Season 1 content) database, see <see cref="ClassicAida"/>.
/// </summary>
/// <remarks>
/// Only Aida is changed: the spawns, drops and excellent drop levels of the other maps, which may have been changed by hand, are kept.
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicAidaUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicAidaUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("C374583E-BF95-415B-847B-CDE914A86D29")]
public class ClassicAidaUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string Name => MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicAidaUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicAidaUpdatePlugIn_Description;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override async ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (!ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            return;
        }

        await ClassicAida.ApplyAsync(context, gameConfiguration).ConfigureAwait(false);
        ClassicFarmSpots.ApplyAida(context, gameConfiguration);
        ClassicMapNpcs.ApplyMap(context, gameConfiguration, ClassicAida.MapNumber);
        ClassicBosses.ApplyDrops(context, gameConfiguration, ClassicAida.MapNumber);
        ClassicPlugInDefaults.AddExcellentDropLevels(gameConfiguration, ClassicAida.MapNumber, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        ClassicPlugInDefaults.AddBossRules(gameConfiguration, ClassicAida.MapNumber, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
    }
}
