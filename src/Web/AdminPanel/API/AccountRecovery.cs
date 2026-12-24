// <copyright file="AccountRecovery.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>The new password which a player sets with the link in a letter.</summary>
public sealed class AccountRecovery
{
    /// <summary>Gets or sets the token of the link.</summary>
    [Required]
    public string Token { get; set; } = string.Empty;

    /// <summary>Gets or sets the new password.</summary>
    [Required]
    public string NewPassword { get; set; } = string.Empty;
}
