// <copyright file="ClassicItemExchangeTiersUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.ItemExchange;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Splits the <see cref="ItemExchangeChatCommandPlugIn"/> of an existing classic (Season 1 content) database into tiers by drop level,
/// so that low excellent items can be exchanged for low items, too.
/// </summary>
/// <remarks>
/// Before, only excellent items of drop level 44 and more could be exchanged, for high items only.
/// The chances of the options are kept; the number of required items is set to 3.
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicItemExchangeTiersUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicItemExchangeTiersUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("D6E1B55A-BF99-40B1-8833-05F6D2852351")]
public class ClassicItemExchangeTiersUpdatePlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug in name.
    /// </summary>
    internal const string PlugInName = "Classic: item exchange tiers";

    /// <summary>
    /// The plug in description.
    /// </summary>
    internal const string PlugInDescription = "Splits the excellent item exchange (/exchange) into three tiers by drop level: excellent items of drop level up to 25 give low items (e.g. Bronze, Silk, Bone, Scale), 26 to 43 give middle items (e.g. Wind, Sphinx, Brass, Spirit, Plate), 44 and more give the high items as before. Every exchange takes 3 excellent items. Only applies to the classic (Season 1 content) data.";

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 11, 30, 12, 00, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            ClassicPlugInDefaults.ApplyItemExchangeTiers(gameConfiguration, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        }

        return ValueTask.CompletedTask;
    }
}
