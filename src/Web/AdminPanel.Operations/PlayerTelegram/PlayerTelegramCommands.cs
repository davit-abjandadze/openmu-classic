// <copyright file="PlayerTelegramCommands.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;

using System.Threading.RateLimiting;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.AccountLinking;

/// <summary>Answers what players write to the Telegram bot.</summary>
/// <remarks>
/// A chat can be linked to several accounts, because many players have more than one. In the chat, the messages are
/// turned on or off for all of them; the website does it for each account.
/// </remarks>
/// <param name="links">The service which links the accounts.</param>
/// <param name="settings">The settings.</param>
internal sealed class PlayerTelegramCommands(AccountLinkService links, PlayerTelegramSettings settings)
{
    /// <summary>The types of messages which the bot sends.</summary>
    public const AccountNotificationTypes AllTypes = AccountNotificationTypes.CharacterDied | AccountNotificationTypes.ServerRestart;

    /// <summary>The commands which Telegram offers in the menu of the chat; each has a text <c>Command_...</c>.</summary>
    public static readonly IReadOnlyList<string> Commands = [PlayerTelegramFarm.Command, "status", "death", "restart", "stop", "help"];

    /// <summary>The wrong codes per chat, so that nobody tries out all of them.</summary>
    private readonly PartitionedRateLimiter<string> _codeLimiter = PartitionedRateLimiter.Create<string, string>(
        chatId => RateLimitPartition.GetFixedWindowLimiter(chatId, _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(10) }));

    /// <summary>Creates the parameter of the link to the bot, with which it links the account without anything being typed.</summary>
    /// <param name="code">The one-time code.</param>
    /// <param name="language">The language of the website.</param>
    /// <returns>The parameter: only letters, digits, <c>-</c> and <c>_</c> are allowed.</returns>
    public static string CreateStartParameter(string code, string? language) => $"{code}_{PlayerTelegramTexts.GetLanguage(language)}";

    /// <summary>Gets the language of the messages of a link.</summary>
    /// <param name="link">The link.</param>
    /// <returns>The language, which is the first part of the identifier; the rest is random.</returns>
    public static string GetLanguage(AccountExternalLink link) => PlayerTelegramTexts.GetLanguage(link.ExternalUserId);

    /// <summary>Gets the command of a message.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The command, without the slash and the name of the bot.</returns>
    public static string GetCommand(string message)
        => message.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Split('@')[0].TrimStart('/').ToLowerInvariant() ?? string.Empty;

    /// <summary>Answers a message.</summary>
    /// <param name="chatId">The identifier of the chat.</param>
    /// <param name="userLanguage">The language of Telegram.</param>
    /// <param name="message">The message.</param>
    /// <returns>The answer.</returns>
    public async ValueTask<string> ExecuteAsync(string chatId, string? userLanguage, string message)
    {
        var parts = message.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var command = GetCommand(message);
        if (command is "start" or "link" && parts.Length == 2)
        {
            return await this.LinkAsync(chatId, userLanguage, parts[1]).ConfigureAwait(false);
        }

        var ownLinks = (await links.GetLinksByUserNameAsync(AccountLinkService.TelegramProvider, chatId).ConfigureAwait(false))
            .Where(link => link.ExternalUserId is not null)
            .OrderBy(link => link.CharacterName, StringComparer.Ordinal)
            .ToList();
        if (ownLinks.Count == 0)
        {
            var language = PlayerTelegramTexts.GetLanguage(userLanguage);
            return PlayerTelegramTexts.Get(language, "NotLinked", PlayerTelegramTexts.GetAccountPage(settings.SiteUrl, language));
        }

        return command switch
        {
            "death" => await this.ToggleAsync(ownLinks, AccountNotificationTypes.CharacterDied).ConfigureAwait(false),
            "restart" => await this.ToggleAsync(ownLinks, AccountNotificationTypes.ServerRestart).ConfigureAwait(false),
            "stop" => await this.StopAsync(ownLinks).ConfigureAwait(false),
            _ => this.GetStatus(ownLinks),
        };
    }

    private static string GetState(string language, bool isOn) => PlayerTelegramTexts.Get(language, isOn ? "On" : "Off");

    private async ValueTask<string> LinkAsync(string chatId, string? userLanguage, string parameter)
    {
        // The link of the website has the language behind the code.
        var separator = parameter.IndexOf('_', StringComparison.Ordinal);
        var language = PlayerTelegramTexts.GetLanguage(separator < 0 ? userLanguage : parameter[(separator + 1)..]);
        var page = PlayerTelegramTexts.GetAccountPage(settings.SiteUrl, language);
        using var permit = this._codeLimiter.AttemptAcquire(chatId);
        if (!permit.IsAcquired
            || await links.LinkAsync(AccountLinkService.TelegramProvider, separator < 0 ? parameter : parameter[..separator], $"{language}-{Guid.NewGuid():N}", chatId).ConfigureAwait(false) is not { } result)
        {
            return PlayerTelegramTexts.Get(language, "InvalidCode", (int)AccountLinkService.CodeValidity.TotalMinutes, page);
        }

        await links.SetNotificationAsync(result.AccountId, AccountLinkService.TelegramProvider, AllTypes, true).ConfigureAwait(false);
        return PlayerTelegramTexts.Get(language, "Linked", result.CharacterName ?? "-");
    }

    private async ValueTask<string> ToggleAsync(IReadOnlyList<AccountExternalLink> ownLinks, AccountNotificationTypes type)
    {
        var isOn = !ownLinks.All(link => link.Notifications.HasFlag(type));
        foreach (var link in ownLinks)
        {
            link.Notifications = await links.SetNotificationAsync(link.AccountId, AccountLinkService.TelegramProvider, type, isOn).ConfigureAwait(false) ?? link.Notifications;
        }

        return this.GetStatus(ownLinks);
    }

    private async ValueTask<string> StopAsync(IReadOnlyList<AccountExternalLink> ownLinks)
    {
        foreach (var link in ownLinks)
        {
            await links.UnlinkAccountAsync(link.AccountId, AccountLinkService.TelegramProvider).ConfigureAwait(false);
        }

        var language = GetLanguage(ownLinks[0]);
        return PlayerTelegramTexts.Get(language, "Stopped", PlayerTelegramTexts.GetAccountPage(settings.SiteUrl, language));
    }

    private string GetStatus(IReadOnlyList<AccountExternalLink> ownLinks)
    {
        var language = GetLanguage(ownLinks[0]);
        var accounts = ownLinks.Select(link => PlayerTelegramTexts.Get(
            language,
            "StatusOfAccount",
            link.CharacterName ?? "-",
            GetState(language, link.Notifications.HasFlag(AccountNotificationTypes.CharacterDied)),
            GetState(language, link.Notifications.HasFlag(AccountNotificationTypes.ServerRestart))));
        return PlayerTelegramTexts.Get(language, "Status", string.Join("\n\n", accounts), PlayerTelegramTexts.GetAccountPage(settings.SiteUrl, language));
    }
}
