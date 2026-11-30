// <copyright file="DonationVipRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

/// <summary>A VIP reward of a donation.</summary>
/// <param name="CharacterName">The exact name of a character of the account.</param>
/// <param name="Days">The number of VIP days.</param>
/// <param name="Reference">The order of the donation.</param>
public sealed record DonationVipRequest(string? CharacterName, int Days, string? Reference);
