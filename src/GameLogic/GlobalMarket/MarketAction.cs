// <copyright file="MarketAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

/// <summary>
/// What a player does on the global market.
/// </summary>
public enum MarketAction
{
    /// <summary>
    /// Puts an item on sale.
    /// </summary>
    Sell,

    /// <summary>
    /// Buys an item.
    /// </summary>
    Buy,

    /// <summary>
    /// Takes an own item off sale or collects a payment.
    /// </summary>
    Take,
}
