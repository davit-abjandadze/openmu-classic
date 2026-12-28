// <copyright file="MarketPurchase.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence;

/// <summary>
/// The purchase of an item on the global market.
/// </summary>
/// <param name="ItemId">The identifier of the item on sale.</param>
/// <param name="BuyerName">The name of the character which buys the item.</param>
/// <param name="InventoryId">The identifier of the inventory of the buyer.</param>
/// <param name="Slot">The free slot of the inventory which gets the item.</param>
/// <param name="Payment">The items of the inventory with which the price is paid.</param>
public sealed record MarketPurchase(Guid ItemId, string BuyerName, Guid InventoryId, byte Slot, IReadOnlyList<MarketPaymentItem> Payment);
