// <copyright file="PlayerTelegramSettings.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;

/// <summary>The settings of the Telegram bot which sends messages to players about their own characters.</summary>
/// <remarks>
/// It has to be a bot of its own: Telegram gives the messages of the players to one program only, so the token
/// must not be the one of another bot which already receives messages.
/// </remarks>
public sealed class PlayerTelegramSettings
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "PlayerTelegram";

    /// <summary>Gets or sets the token which @BotFather gave for the bot; there is no bot while it's empty.</summary>
    public string BotToken { get; set; } = string.Empty;

    /// <summary>Gets or sets the public address of the website, on which players link their account, e.g. <c>https://mu.example.com</c>.</summary>
    public string SiteUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the address of the Telegram Bot API. Only change it for a test.</summary>
    public string ApiUrl { get; set; } = "https://api.telegram.org";

    /// <summary>Gets a value indicating whether there is a bot.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(this.BotToken);
}
