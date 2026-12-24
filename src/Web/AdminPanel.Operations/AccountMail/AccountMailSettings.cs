// <copyright file="AccountMailSettings.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.AccountMail;

/// <summary>
/// Settings of the letters to players, from the <c>AccountMail</c> section (environment: <c>AccountMail__Host</c>, ...).
/// </summary>
public sealed class AccountMailSettings
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "AccountMail";

    /// <summary>Gets or sets the SMTP server; no letters are sent while it's empty.</summary>
    public string Host { get; set; } = string.Empty;

    /// <summary>Gets or sets the port of the SMTP server. It has to be one with STARTTLS; 465 (TLS from the start) isn't supported.</summary>
    public int Port { get; set; } = 587;

    /// <summary>Gets or sets a value indicating whether the connection is encrypted. Only turn it off for a test server on the same computer.</summary>
    public bool UseTls { get; set; } = true;

    /// <summary>Gets or sets the user name for the SMTP server; no login when it's empty.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Gets or sets the password for the SMTP server.</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>Gets or sets the address from which the letters come.</summary>
    public string From { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the server, as the sender and in the letters.</summary>
    public string ServerName { get; set; } = "OpenMU";

    /// <summary>Gets or sets the public address of the website, to which the links in the letters lead, e.g. <c>https://mu.example.com</c>.</summary>
    public string SiteUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the number of letters which are sent per day at most, so that nobody uses up the quota of the mail service.</summary>
    public int MaximumPerDay { get; set; } = 250;

    /// <summary>Gets a value indicating whether letters can be sent.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(this.Host) && !string.IsNullOrWhiteSpace(this.From) && !string.IsNullOrWhiteSpace(this.SiteUrl);
}
