// <copyright file="IMarketSalePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.GlobalMarket;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A plugin interface which is called when an item was sold on the global market.
/// </summary>
/// <remarks>
/// In contrast to the <see cref="IPlayerDealPlugIn"/>, the seller usually isn't there.
/// The sale can't be prevented or undone anymore.
/// </remarks>
[Guid("5E0B7E0A-7B0B-4C1C-9C53-1C6D5B1F9E42")]
[PlugInPoint("Market sale finished", "Is called when an item was sold on the global market.")]
public interface IMarketSalePlugIn
{
    /// <summary>
    /// Is called when an item was sold on the global market.
    /// </summary>
    /// <param name="sale">The sale.</param>
    ValueTask ItemSoldAsync(MarketSale sale);
}
