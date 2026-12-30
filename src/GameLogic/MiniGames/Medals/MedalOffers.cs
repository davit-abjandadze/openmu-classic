// <copyright file="MedalOffers.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.MiniGames.Medals;

/// <summary>
/// The items which the <see cref="MedalMerchantPlugIn"/> sells for silver medals.
/// </summary>
/// <param name="Id">The identifier of these offers. Other offers, e.g. after a change of the configuration, have another one.</param>
/// <param name="Offers">The offers, in the order of the configuration.</param>
public sealed record MedalOffers(Guid Id, IReadOnlyList<MedalOffer> Offers);
