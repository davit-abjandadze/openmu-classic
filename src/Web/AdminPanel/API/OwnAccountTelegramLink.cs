// <copyright file="OwnAccountTelegramLink.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>The request of a signed in player for the link to the Telegram bot.</summary>
public sealed class OwnAccountTelegramLink
{
    /// <summary>Gets or sets the stamp which the sign-in gave.</summary>
    [Required]
    public string Stamp { get; set; } = string.Empty;

    /// <summary>Gets or sets the language of the website, which becomes the one of the messages.</summary>
    public string? Language { get; set; }
}
