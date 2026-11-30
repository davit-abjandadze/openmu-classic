// <copyright file="ClassicJewelOfGuardianDropUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Lets the monsters of the normal maps of an existing classic (Season 1 content) database drop the Jewel of Guardian,
/// see <see cref="ClassicCastleSiege.ApplyJewelOfGuardianDrop"/>.
/// </summary>
/// <remarks>
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicJewelOfGuardianDropUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicJewelOfGuardianDropUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("712D250B-B327-4099-A5D8-2BFA2E02F273")]
public class ClassicJewelOfGuardianDropUpdatePlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug in name.
    /// </summary>
    internal const string PlugInName = "Classic: Jewel of Guardian drop";

    /// <summary>
    /// The plug in description.
    /// </summary>
    internal const string PlugInDescription = "Monsters of at least level 50 drop the Jewel of Guardian with a chance of 0.2 % on all maps which have the common jewel drop. The attackers need it for the Life Stone mix and the defenders to upgrade the gates and statues; before, it only dropped in the Land of Trials, which only the castle owner can open. Only applies to the classic (Season 1 content) data.";

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 11, 30, 18, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    public override IEnumerable<UpdateDependency> DependsOn => [typeof(ClassicCastleSiegeRewardsUpdatePlugIn).GUID];

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            ClassicCastleSiege.ApplyJewelOfGuardianDrop(context, gameConfiguration);
        }

        return ValueTask.CompletedTask;
    }
}
