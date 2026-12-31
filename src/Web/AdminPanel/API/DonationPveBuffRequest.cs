// <copyright file="DonationPveBuffRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

/// <summary>A buff against monsters as the reward of a donation, optionally together with VIP days.</summary>
/// <param name="CharacterName">The exact name of a character of the account.</param>
/// <param name="Days">The number of days of the buff.</param>
/// <param name="VipDays">The number of VIP days; <c>0</c> for none.</param>
/// <param name="Reference">The order of the donation.</param>
public sealed record DonationPveBuffRequest(string? CharacterName, int Days, int VipDays, string? Reference);
