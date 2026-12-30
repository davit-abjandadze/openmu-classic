// <copyright file="DonationClassChangeRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

/// <summary>Another class for a character as the reward of a donation.</summary>
/// <param name="LoginName">The exact login name of the donor, who may only change an own character.</param>
/// <param name="CharacterName">The exact name of the character.</param>
/// <param name="ClassNumber">The number of the new class, as at the creation of a character.</param>
/// <param name="Reference">The order of the donation.</param>
public sealed record DonationClassChangeRequest(string? LoginName, string? CharacterName, byte ClassNumber, string? Reference);
