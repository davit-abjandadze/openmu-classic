// <copyright file="DonationFarmReturnRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

/// <summary>The return to the hunting grounds as the reward of a donation.</summary>
/// <param name="LoginName">The exact login name of the donor.</param>
/// <param name="Reference">The order of the donation.</param>
public sealed record DonationFarmReturnRequest(string? LoginName, string? Reference);
