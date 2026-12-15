// <copyright file="ClassicSecondClassSkillsUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Offers all skills of the second classes in an existing classic (Season 1 content) database:
/// <list type="bullet">
///   <item>The scrolls of Decay, Ice Storm and Nova of the Soul Master, which the <see cref="ClassicRemovedSkillScrollsUpdatePlugIn"/>
///     deactivated, drop again and are sold by Pasi the Mage.</item>
///   <item>Hanzo the Blacksmith also sells the Orb of Fire Slash of the Magic Gladiator, see <see cref="ClassicMerchantStores"/>.</item>
///   <item>The Broken Sword +1 of the Secret of the Dark Stone, the quest of Marlon which unlocks the combo of the Blade Knight,
///     drops with the chance of the other quest items, see <see cref="ClassicRates.QuestItemDropChance"/>.</item>
/// </list>
/// </summary>
/// <remarks>
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// Marlon himself is placed by the <see cref="ClassicMapNpcsUpdatePlugIn"/>.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicSecondClassSkillsUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicSecondClassSkillsUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("510429B5-D935-4E99-B27C-BEFE4E1D464D")]
public class ClassicSecondClassSkillsUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string Name => Properties.PlugInResources.ClassicSecondClassSkillsUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => Properties.PlugInResources.ClassicSecondClassSkillsUpdatePlugIn_Description;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 15, 12, 00, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    /// <remarks>
    /// The removal of the scrolls of the Soul Master has to be applied first, so it doesn't deactivate them again.
    /// </remarks>
    public override IEnumerable<UpdateDependency> DependsOn => [typeof(ClassicRemovedSkillScrollsUpdatePlugIn).GUID];

    /// <inheritdoc />
    protected override async ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (!ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            return;
        }

        foreach (var item in gameConfiguration.Items.Where(i => i.Group == ClassicRemovedSkillScrollsUpdatePlugIn.ScrollsGroup
                     && i.Number is ClassicRemovedSkillScrollsUpdatePlugIn.DecayNumber or ClassicRemovedSkillScrollsUpdatePlugIn.IceStormNumber or ClassicRemovedSkillScrollsUpdatePlugIn.NovaNumber))
        {
            item.IsActive = true;
        }

        await ClassicMerchantStores.ApplyAsync(context, gameConfiguration).ConfigureAwait(false);
        ClassicRates.ApplyComboQuestItemDropChance(gameConfiguration);
    }
}
