// <copyright file="MarketSortOrder.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

/// <summary>
/// The order of the items on the global market.
/// </summary>
public enum MarketSortOrder
{
    /// <summary>
    /// The newest listings first.
    /// </summary>
    Newest,

    /// <summary>
    /// The items with the highest level first.
    /// </summary>
    HighestLevel,

    /// <summary>
    /// The lowest price first. It needs a currency.
    /// </summary>
    LowestPrice,

    /// <summary>
    /// The highest price first. It needs a currency.
    /// </summary>
    HighestPrice,

    /// <summary>
    /// The items with the lowest level first.
    /// </summary>
    LowestLevel,
}
