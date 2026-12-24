// <copyright file="OwnAccountPassword.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>The password which the owner of an account gave.</summary>
public sealed class OwnAccountPassword
{
    /// <summary>Gets or sets the password, which is never returned or audited.</summary>
    [Required]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;
}
