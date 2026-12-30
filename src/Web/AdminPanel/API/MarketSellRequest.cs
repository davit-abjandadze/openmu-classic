// <copyright file="MarketSellRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>An item which a signed in player puts on the global market.</summary>
public sealed class MarketSellRequest
{
    /// <summary>Gets or sets the stamp which the sign-in gave.</summary>
    [Required]
    public string Stamp { get; set; } = string.Empty;

    /// <summary>Gets or sets the identifier of the item.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets the version of the item which was shown to the player.</summary>
    [Required]
    public string ItemVersion { get; set; } = string.Empty;

    /// <summary>Gets or sets the amounts by the keys of the currencies, for all pieces together.</summary>
    [Required]
    public Dictionary<string, int> Price { get; set; } = [];

    /// <summary>Gets or sets the number of pieces of a stack which are sold; or <c>null</c>, to sell the whole item.</summary>
    public int? Pieces { get; set; }
}
