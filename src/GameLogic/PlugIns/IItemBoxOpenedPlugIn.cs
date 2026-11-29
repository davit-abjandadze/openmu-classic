// <copyright file="IItemBoxOpenedPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A plugin interface which is called when a player opened an item box, e.g. a Box of Kundun, by dropping it.
/// </summary>
[Guid("6E3B9D27-4A1C-4F85-B0D2-7C9E5A3F1B48")]
[PlugInPoint("Item box opened", "Plugins which are called when a player opened an item box, e.g. a Box of Kundun.")]
public interface IItemBoxOpenedPlugIn
{
    /// <summary>
    /// Is called when a player opened an item box.
    /// </summary>
    /// <param name="player">The player who opened the box.</param>
    /// <param name="box">The opened box. It's removed from the inventory after this call.</param>
    /// <param name="droppedItem">The item which dropped from the box, or <see langword="null"/> if no item dropped, e.g. only money.</param>
    ValueTask ItemBoxOpenedAsync(Player player, Item box, Item? droppedItem);
}
