// <copyright file="PlayerDeal.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.TradeLog;

/// <summary>
/// A finished trade between two players, or a sale in a personal store.
/// </summary>
/// <param name="IsStoreSale">If set to <c>true</c>, the first player sold an item in its personal store to the second one. Otherwise, they traded.</param>
/// <param name="First">What the first player gave.</param>
/// <param name="Second">What the second player gave.</param>
public sealed record PlayerDeal(bool IsStoreSale, PlayerDealShare First, PlayerDealShare Second);
