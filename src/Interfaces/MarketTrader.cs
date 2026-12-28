// <copyright file="MarketTrader.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// The character with which an account is in the game, so that it can use the <see cref="IGlobalMarket"/>.
/// </summary>
/// <param name="CharacterName">The name of the character.</param>
/// <param name="IsBusy">If set to <c>true</c>, the character does something else, e.g. a trade, so it can't use the market now.</param>
/// <param name="Items">The items of the inventory which can be sold.</param>
public sealed record MarketTrader(string CharacterName, bool IsBusy, IReadOnlyList<MarketTraderItem> Items);
