// <copyright file="IItemSellingToMerchantPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.ComponentModel;
using System.Runtime.InteropServices;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A plugin interface which is called when an item is about to be sold to a merchant npc.
/// </summary>
[Guid("E6A41F6D-345E-428B-B6A8-1BAEC4C3F148")]
[PlugInPoint("Item selling to merchant npc", "Plugins which are called when an item is about to be sold to a merchant npc.")]
public interface IItemSellingToMerchantPlugIn
{
    /// <summary>
    /// Is called when an item is about to be sold to a merchant npc.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="item">The item.</param>
    /// <param name="eventArgs">The <see cref="CancelEventArgs"/> instance containing the event data. The sale can be cancelled by setting <see cref="CancelEventArgs.Cancel"/> to <c>true</c>.</param>
    void ItemSelling(Player player, Item item, CancelEventArgs eventArgs);
}
