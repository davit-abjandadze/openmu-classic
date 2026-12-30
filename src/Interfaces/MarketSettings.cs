// <copyright file="MarketSettings.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// The settings of the <see cref="IGlobalMarket"/>.
/// </summary>
/// <param name="MaximumListings">The maximum number of listings of an account.</param>
/// <param name="MaximumAmount">The maximum amount of each currency of a price.</param>
/// <param name="ListingHours">The maximum number of hours for which an item is on sale; or <c>null</c>, if there is no limit.</param>
/// <param name="Currencies">The keys of the currencies.</param>
public sealed record MarketSettings(int MaximumListings, int MaximumAmount, double? ListingHours, IReadOnlyList<string> Currencies);
