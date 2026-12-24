// <copyright file="AccountMailConfirmationRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>The request for a letter with which a player confirms an e-mail address.</summary>
public sealed class AccountMailConfirmationRequest
{
    /// <summary>Gets or sets the password of the account.</summary>
    [Required]
    public string Password { get; set; } = string.Empty;

    /// <summary>Gets or sets the address.</summary>
    [Required]
    public string EMail { get; set; } = string.Empty;

    /// <summary>Gets or sets the language of the letter, e.g. <c>ka</c>.</summary>
    public string? Language { get; set; }
}
