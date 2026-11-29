// <copyright file="ClassicItemExchangeHigherItemsUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.ItemExchange;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Lets the <see cref="ItemExchangeChatCommandPlugIn"/> of an existing classic (Season 1 content) database take higher excellent items
/// for lower items, and adds the Leather, Pad and Vine sets to the low items.
/// </summary>
/// <remarks>
/// Before, the low and middle tiers took only excellent items of drop level 0 to 25 and 26 to 43.
/// The chances of the options are kept.
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicItemExchangeHigherItemsUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicItemExchangeHigherItemsUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("8D6C2884-4462-431E-A12C-133D49247754")]
public class ClassicItemExchangeHigherItemsUpdatePlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The plug in name.
    /// </summary>
    internal const string PlugInName = "Classic: higher items for lower exchange items";

    /// <summary>
    /// The plug in description.
    /// </summary>
    internal const string PlugInDescription = "Lets the excellent item exchange (/exchange) take higher excellent items for lower items: low items take excellent items of drop level 0 and more, middle items 26 and more, high items 44 and more as before. A low excellent item still can't be given in for a higher item. Adds the Leather, Pad and Vine sets to the low items. The chances of the options are kept. Only applies to the classic (Season 1 content) data.";

    /// <inheritdoc />
    public override string Name => PlugInName;

    /// <inheritdoc />
    public override string Description => PlugInDescription;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 11, 30, 18, 00, 0, DateTimeKind.Utc);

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
