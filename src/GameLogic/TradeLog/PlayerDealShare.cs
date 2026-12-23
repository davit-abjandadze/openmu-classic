// <copyright file="PlayerDealShare.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.TradeLog;

/// <summary>
/// What a player gave to the other one in a <see cref="PlayerDeal"/>.
/// </summary>
/// <param name="Player">The player.</param>
/// <param name="Items">The items.</param>
/// <param name="Money">The amount of zen.</param>
/// <param name="Coins">The amount of coins of the account, which can be the price in a personal store.</param>
/// <param name="CoinType">The type of the <paramref name="Coins"/>.</param>
public sealed record PlayerDealShare(Player Player, IReadOnlyCollection<Item> Items, int Money, int Coins = 0, CashShopCoinType? CoinType = null);
