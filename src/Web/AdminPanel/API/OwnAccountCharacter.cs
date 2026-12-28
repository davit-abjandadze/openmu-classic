// <copyright file="OwnAccountCharacter.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>A character of a signed in player.</summary>
public sealed class OwnAccountCharacter
{
    /// <summary>Gets or sets the stamp which the sign-in gave.</summary>
    [Required]
    public string Stamp { get; set; } = string.Empty;

    /// <summary>Gets or sets the exact name of the character.</summary>
    [Required]
    public string Character { get; set; } = string.Empty;
}
