// <copyright file="DonationVaultExpansionRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

/// <summary>A vault expansion reward of a donation.</summary>
/// <param name="LoginName">The exact login name of the donor.</param>
/// <param name="Reference">The order of the donation.</param>
public sealed record DonationVaultExpansionRequest(string? LoginName, string? Reference);
