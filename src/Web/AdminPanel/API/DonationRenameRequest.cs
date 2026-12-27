// <copyright file="DonationRenameRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

/// <summary>A new name for a character as the reward of a donation.</summary>
/// <param name="LoginName">The exact login name of the donor, who may only rename an own character.</param>
/// <param name="CharacterName">The exact current name of the character.</param>
/// <param name="NewName">The new name.</param>
/// <param name="Reference">The order of the donation.</param>
public sealed record DonationRenameRequest(string? LoginName, string? CharacterName, string? NewName, string? Reference);
