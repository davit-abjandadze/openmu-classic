// <copyright file="IPlayerDealPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.TradeLog;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A plugin interface which is called when two players finished a trade, or a sale in a personal store.
/// </summary>
/// <remarks>
/// In contrast to <see cref="IItemTradedToOtherPlayerPlugIn"/> and <see cref="IItemSoldToOtherPlayerPlugIn"/>,
/// it's called once for the whole deal, with everything what both players gave, including the money.
/// The deal can't be prevented or undone anymore.
/// </remarks>
[Guid("E8100233-CE80-4912-976E-DA5B0897D67A")]
[PlugInPoint("Player deal finished", "Is called when two players finished a trade, or a sale in a personal store.")]
public interface IPlayerDealPlugIn
{
    /// <summary>
    /// Is called when two players finished a trade, or a sale in a personal store.
    /// </summary>
    /// <param name="deal">The deal.</param>
    ValueTask DealFinishedAsync(PlayerDeal deal);
}
