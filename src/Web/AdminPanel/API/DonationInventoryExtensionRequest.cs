// <copyright file="DonationInventoryExtensionRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

/// <summary>An inventory extension reward of a donation.</summary>
/// <param name="CharacterName">The exact name of the character.</param>
/// <param name="Count">The number of inventory extensions.</param>
/// <param name="Reference">The order of the donation.</param>
public sealed record DonationInventoryExtensionRequest(string? CharacterName, int Count, string? Reference);
