// <copyright file="VipIconPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Shows the players of a VIP account (see <see cref="Stats.IsVip"/>) an icon next to their effects, with the time until the VIP
/// status ends.
/// </summary>
[Guid("F8D0EE15-C49E-44BD-8314-364534E4322D")]
[PlugIn]
[Display(Name = nameof(PlugInResources.VipIconPlugIn_Name), Description = nameof(PlugInResources.VipIconPlugIn_Description), ResourceType = typeof(PlugInResources))]
public sealed class VipIconPlugIn : IObjectAddedToMapPlugIn
{
    /// <summary>
    /// The number of the effect of the icon, a golden medal. The client has a fixed list of them, so it can't be configured;
    /// this one is otherwise the effect of the item Gladiator's Honor, which isn't available on a server with Season 1 content.
    /// </summary>
    public const byte EffectNumber = 103;

    private static readonly AccountStatusIcon Icon = new(EffectNumber, "VIP", Stats.IsVip);

    /// <summary>Gets or sets the clock; tests replace it.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <inheritdoc />
    public ValueTask ObjectAddedToMapAsync(GameMap map, ILocateable addedObject)
        => addedObject is Player player ? Icon.ShowAsync(player, this.Clock.GetUtcNow().UtcDateTime) : ValueTask.CompletedTask;
}
