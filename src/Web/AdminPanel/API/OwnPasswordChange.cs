// <copyright file="OwnPasswordChange.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>A password change by the owner of an account; the operations layer enforces the game's password limits.</summary>
public sealed class OwnPasswordChange
{
    /// <summary>Gets or sets the current password, which is never returned or audited.</summary>
    [Required]
    [DataType(DataType.Password)]
    public string CurrentPassword { get; set; } = string.Empty;

    /// <summary>Gets or sets the new password, which is never returned or audited.</summary>
    [Required]
    [DataType(DataType.Password)]
    public string NewPassword { get; set; } = string.Empty;
}
