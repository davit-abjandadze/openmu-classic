// <copyright file="MarketTraderItem.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// An item of the inventory of a <see cref="MarketTrader"/>.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Slot">The slot of the item in the inventory.</param>
/// <param name="Version">The version, which changes with the item, so that nobody sells something else than what was shown.</param>
/// <param name="Description">The description of the item as JSON.</param>
public sealed record MarketTraderItem(Guid Id, byte Slot, string Version, string Description);
