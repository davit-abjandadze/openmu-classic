// <copyright file="ClassicBoxesUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Changes the boxes of an existing classic (Season 1 content) database: monsters drop the Box of Heaven,
/// which drops a normal +7 to +11 weapon or armor piece, Caren the Barmaid sells the Box of Kundun +1 to +4,
/// the Boxes of Kundun always give an excellent item, but not the Archangel weapons, and only the strongest bosses drop the +5.
/// </summary>
/// <remarks>
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicBoxesUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicBoxesUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("65663747-3C6C-44B5-B08A-E61A0AFE491E")]
public class ClassicBoxesUpdatePlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug in name.
    /// </summary>
    internal const string PlugInName = "Classic: Box of Heaven and Boxes of Kundun";

    /// <summary>
    /// The plug in description.
    /// </summary>
    internal const string PlugInDescription = "Monsters of level 30 and above drop the Box of Heaven (0.1% chance), which always drops normal +7 to +11 equipment up to drop level 59 (Dragon Armor), Caren the Barmaid sells the Box of Kundun +1 to +4, the Boxes of Kundun always give an excellent item instead of zen, but not the excellent Archangel weapons, and only the Dark Phoenix and Hell Maine drop the Box of Kundun +5: Caren doesn't sell it, the Golden Tantalos drops the +4 instead. Only applies to the classic (Season 1 content) data.";

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 11, 20, 12, 00, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    /// <remarks>
    /// Version 2 moves the Archangel weapons from the Box of Kundun +4 to the +5.
    /// Version 3 holds the Box of Kundun +5 back: Caren the Barmaid doesn't sell it anymore, and the Golden Tantalos drops the +4 instead.
    /// Version 4 caps Box of Heaven rewards at the drop level of Dragon Armor.
    /// Version 5 removes the Archangel weapons from the Box of Kundun +5.
    /// Version 6 lets the Boxes of Kundun always give an excellent item, instead of zen in 10 % of the cases.
    /// </remarks>
    public override int Version => 6;

    /// <inheritdoc />
    public override DateTime UpdatedAt => new(2026, 12, 24, 12, 00, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    /// <remarks>
    /// The Box of Heaven drops only active items, so the Magic Gladiator items have to be activated first.
    /// </remarks>
    public override IEnumerable<UpdateDependency> DependsOn => [typeof(ClassicMagicGladiatorUpdatePlugIn).GUID];

    /// <inheritdoc />
    protected override async ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration, int? installedVersion)
    {
        if (installedVersion is null or < 3)
        {
            await this.ApplyAsync(context, gameConfiguration).ConfigureAwait(false);
            return;
        }

        // Keep the owner's other reward selection and the merchant stores when upgrading from version 3 or later.
        if (ClassicContentRestriction.IsClassic(gameConfiguration) && ClassicBoxes.GetBoxOfLuck(gameConfiguration) is { } box)
        {
            foreach (var group in box.DropItems.Where(g => g.SourceItemLevel == ClassicBoxes.BoxOfHeavenLevel))
            {
                foreach (var item in group.PossibleItems.Where(i => i.DropLevel > ClassicBoxes.BoxOfHeavenMaximumDropLevel).ToList())
                {
                    group.PossibleItems.Remove(item);
                }
            }

            ClassicBoxes.RemoveArchangelWeapons(box, ClassicBoxes.LastBoxOfKundunLevel);
            await ClassicBoxes.LetBoxesOfKundunAlwaysGiveItemsAsync(context, box).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    protected override async ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            await ClassicBoxes.ApplyAsync(context, gameConfiguration).ConfigureAwait(false);
        }
    }
}
