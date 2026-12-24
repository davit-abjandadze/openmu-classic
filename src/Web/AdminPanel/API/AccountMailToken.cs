// <copyright file="AccountMailToken.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>The token of the link in a letter.</summary>
public sealed class AccountMailToken
{
    /// <summary>Gets or sets the token.</summary>
    [Required]
    public string Token { get; set; } = string.Empty;
}
