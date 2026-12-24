// <copyright file="OwnAccountSession.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>The session of a signed in player.</summary>
public sealed class OwnAccountSession
{
    /// <summary>Gets or sets the stamp which the sign-in gave.</summary>
    [Required]
    public string Stamp { get; set; } = string.Empty;
}
