// <copyright file="MarketListingRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>A listing of the global market with which a signed in player does something.</summary>
public sealed class MarketListingRequest
{
    /// <summary>Gets or sets the stamp which the sign-in gave.</summary>
    [Required]
    public string Stamp { get; set; } = string.Empty;

    /// <summary>Gets or sets the identifier of the listing.</summary>
    public Guid ListingId { get; set; }
}
