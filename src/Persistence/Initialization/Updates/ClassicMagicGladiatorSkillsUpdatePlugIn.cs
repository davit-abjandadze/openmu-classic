// <copyright file="ClassicMagicGladiatorSkillsUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Activates the Crystal of Flame Strike and the Scroll of Gigantic Storm in an existing classic database
/// and puts them into the store of Hanzo the Blacksmith (see <see cref="ClassicMagicGladiatorSkills"/>).
/// </summary>
/// <remarks>
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicMagicGladiatorSkillsUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicMagicGladiatorSkillsUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("7B34BC04-6A05-4F7D-97E6-37769BD99523")]
public class ClassicMagicGladiatorSkillsUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string Name => Properties.PlugInResources.ClassicMagicGladiatorSkillsUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => Properties.PlugInResources.ClassicMagicGladiatorSkillsUpdatePlugIn_Description;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 16, 20, 00, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    /// <remarks>
    /// The store update has to be applied first, it would remove the items from the store otherwise.
    /// </remarks>
    public override IEnumerable<UpdateDependency> DependsOn => [typeof(ClassicSecondClassSkillsUpdatePlugIn).GUID];

    /// <inheritdoc />
    protected override async ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (!ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            return;
        }

        ClassicMagicGladiatorSkills.Apply(gameConfiguration);
        await ClassicMerchantStores.ApplyAsync(context, gameConfiguration).ConfigureAwait(false);
    }
}
