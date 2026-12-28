// <copyright file="MarketWindowListing.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

/// <summary>
/// An item in the window of the global market in the game client.
/// </summary>
/// <param name="Id">The identifier of the listing.</param>
/// <param name="IsOwn">If set to <c>true</c>, the item belongs to the player.</param>
/// <param name="IsSold">If set to <c>true</c>, the item is sold and its payment waits.</param>
/// <param name="CharacterName">The name of the seller; when it's sold, the one of the buyer.</param>
/// <param name="Price">The price.</param>
/// <param name="Item">The item. A sold one has no options, because the buyer has it.</param>
public sealed record MarketWindowListing(Guid Id, bool IsOwn, bool IsSold, string CharacterName, MarketPrice Price, Item Item);
