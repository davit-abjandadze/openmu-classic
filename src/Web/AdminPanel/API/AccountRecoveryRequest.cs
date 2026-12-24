// <copyright file="AccountRecoveryRequest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>The request for a letter with which a player sets a new password.</summary>
public sealed class AccountRecoveryRequest
{
    /// <summary>Gets or sets the login name or the confirmed e-mail address.</summary>
    [Required]
    public string Account { get; set; } = string.Empty;

    /// <summary>Gets or sets the language of the letter, e.g. <c>ka</c>.</summary>
    public string? Language { get; set; }
}
