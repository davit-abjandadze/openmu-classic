// <copyright file="ClassicIcarusMonsterStrengthUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Sets the stats of Phantom Knight, Drakan, Alpha Crust and Great Drakan of an existing classic (Season 1 content)
/// database, see <see cref="ClassicIcarusMonsters"/>.
/// </summary>
/// <remarks>
/// It made these monsters stronger before. Since <see cref="ClassicIcarusMonsterOriginalStrengthUpdatePlugIn"/>
/// it sets the original values as well, so the result doesn't depend on the order of the updates.
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicIcarusMonsterStrengthUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicIcarusMonsterStrengthUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("3B9D7E15-A4C2-4F86-9E1B-52D0C7A86F31")]
public class ClassicIcarusMonsterStrengthUpdatePlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug in name.
    /// </summary>
    internal const string PlugInName = "Classic: Icarus monster strength";

    /// <summary>
    /// The plug in description.
    /// </summary>
    internal const string PlugInDescription = "Sets the damage, attack rate, defense rate, health and defense of Phantom Knight, Drakan, Alpha Crust and Great Drakan to the original values (e.g. Great Drakan 50k health). Customized values of these stats are overwritten. Only applies to the classic (Season 1 content) data.";

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => false;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 11, 25, 14, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            ClassicIcarusMonsters.Apply(context, gameConfiguration);
        }

        return ValueTask.CompletedTask;
    }
}
