// <copyright file="OwnAccountNotification.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.ComponentModel.DataAnnotations;

/// <summary>The request of a signed in player to turn messages about the own characters on or off.</summary>
public sealed class OwnAccountNotification
{
    /// <summary>Gets or sets the stamp which the sign-in gave.</summary>
    [Required]
    public string Stamp { get; set; } = string.Empty;

    /// <summary>Gets or sets the service: <c>discord</c> or <c>telegram</c>.</summary>
    [Required]
    public string Service { get; set; } = string.Empty;

    /// <summary>Gets or sets the type of the messages: <c>death</c>, <c>restart</c> or, only in Telegram, <c>level</c>.</summary>
    [Required]
    public string Type { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the messages are turned on.</summary>
    public bool Enabled { get; set; }
}
