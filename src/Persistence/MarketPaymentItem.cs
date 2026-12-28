// <copyright file="MarketPaymentItem.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence;

/// <summary>
/// An item with which a purchase on the global market is paid.
/// </summary>
/// <param name="ItemId">The identifier of the item.</param>
/// <param name="Pieces">
/// The number of pieces which are taken from a stack, which keeps the other ones; <c>null</c>, if the whole item is paid.
/// </param>
public sealed record MarketPaymentItem(Guid ItemId, int? Pieces = null);
