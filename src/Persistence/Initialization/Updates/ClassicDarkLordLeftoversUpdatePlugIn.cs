// <copyright file="ClassicDarkLordLeftoversUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Removes the leftovers of the Dark Lord from an existing classic (Season 1 content) database: the drops of the
/// Crest of Monarch and the Spirit, the Spirit itself and the Pet Trainer, see <see cref="ClassicDarkLordLeftovers"/>.
/// </summary>
/// <remarks>
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicDarkLordLeftoversUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicDarkLordLeftoversUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("B1EEA1AD-3A5C-4327-A884-8E40FB739BB5")]
public class ClassicDarkLordLeftoversUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string Name => Properties.PlugInResources.ClassicDarkLordLeftoversUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => Properties.PlugInResources.ClassicDarkLordLeftoversUpdatePlugIn_Description;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 15, 20, 00, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    /// <remarks>
    /// The Season 6 update which adds the drop group of the Crest of Monarch to Icarus has to be applied first, so it doesn't add it again.
    /// </remarks>
    public override IEnumerable<UpdateDependency> DependsOn => [typeof(AddCrestOfMonarchDropGroupUpdateSeason6).GUID];

    /// <inheritdoc />
    protected override async ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (!ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            return;
        }

        await ClassicDarkLordLeftovers.ApplyAsync(context, gameConfiguration).ConfigureAwait(false);
    }
}
