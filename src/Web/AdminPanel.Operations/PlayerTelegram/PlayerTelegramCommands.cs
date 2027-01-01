// <copyright file="PlayerTelegramCommands.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;

using System.Threading.RateLimiting;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.AccountLinking;

/// <summary>Answers what players write to the Telegram bot, and the buttons with which they choose what it writes.</summary>
/// <remarks>
/// A chat can be linked to several accounts, because many players have more than one. Each account has its own settings,
/// so the chat asks for the account whenever there is more than one.
/// </remarks>
/// <param name="links">The service which links the accounts.</param>
/// <param name="settings">The settings.</param>
internal sealed class PlayerTelegramCommands(AccountLinkService links, PlayerTelegramSettings settings)
{
    /// <summary>The types of messages which the bot sends.</summary>
    public const AccountNotificationTypes AllTypes = AccountNotificationTypes.CharacterDied | AccountNotificationTypes.ServerRestart | AccountNotificationTypes.MaximumLevelReached;

    /// <summary>The maximum number of accounts or characters in one message. Telegram allows 100 buttons and 4096 characters.</summary>
    public const int MaximumEntries = 80;

    /// <summary>The commands which Telegram offers in the menu of the chat; each has a text <c>Command_...</c>.</summary>
    public static readonly IReadOnlyList<string> Commands =
    [
        PlayerTelegramFarm.Command,
        "status",
        AccountNotificationKeywords.CharacterDied,
        AccountNotificationKeywords.ServerRestart,
        AccountNotificationKeywords.MaximumLevelReached,
        "stop",
        "help",
    ];

    /// <summary>Opens the settings of an account.</summary>
    private const string AccountAction = "ac";

    /// <summary>Turns a type of messages on or off, below the settings of an account.</summary>
    private const string AccountOnAction = "a1";
    private const string AccountOffAction = "a0";

    /// <summary>Turns a type of messages on or off, below the list of all accounts.</summary>
    private const string ListOnAction = "l1";
    private const string ListOffAction = "l0";

    private const string AskToUnlinkAction = "aq";
    private const string UnlinkAction = "un";

    /// <summary>The target of a button which is meant for all accounts of the chat.</summary>
    private const string AllAccounts = "*";

    /// <summary>The types of messages, by the keyword which is also their command, with the icon of their messages. Each has a text <c>Type_...</c>.</summary>
    private static readonly IReadOnlyList<(string Keyword, string Icon)> Types =
    [
        (AccountNotificationKeywords.CharacterDied, "☠️"),
        (AccountNotificationKeywords.ServerRestart, "🔄"),
        (AccountNotificationKeywords.MaximumLevelReached, "🎉"),
    ];

    private static readonly HashSet<string> Actions = [AccountAction, AccountOnAction, AccountOffAction, ListOnAction, ListOffAction, AskToUnlinkAction, UnlinkAction];

    /// <summary>The wrong codes per chat, so that nobody tries out all of them.</summary>
    private readonly PartitionedRateLimiter<string> _codeLimiter = PartitionedRateLimiter.Create<string, string>(
        chatId => RateLimitPartition.GetFixedWindowLimiter(chatId, _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(10) }));

    /// <summary>The pressed buttons per chat. There are more than for the hunting grounds, because each account has its own ones.</summary>
    private readonly PartitionedRateLimiter<string> _buttonLimiter = PartitionedRateLimiter.Create<string, string>(
        chatId => RateLimitPartition.GetFixedWindowLimiter(chatId, _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));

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

    /// <summary>Determines whether a pressed button is handled by <see cref="PressAsync"/>.</summary>
    /// <param name="data">The data of the button.</param>
    /// <returns><c>true</c>, if it's one of these buttons.</returns>
    public static bool IsButton(string data) => Actions.Contains(data.Split(':', 2)[0]);

    /// <summary>Answers a message.</summary>
    /// <param name="chatId">The identifier of the chat.</param>
    /// <param name="userLanguage">The language of Telegram.</param>
    /// <param name="message">The message.</param>
    /// <returns>The answer.</returns>
    public async ValueTask<TelegramMessage> ExecuteAsync(string chatId, string? userLanguage, string message)
    {
        var parts = message.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var command = GetCommand(message);
        if (command is "start" or "link" && parts.Length == 2)
        {
            return new(chatId, await this.LinkAsync(chatId, userLanguage, parts[1]).ConfigureAwait(false));
        }

        var ownLinks = await this.GetOwnLinksAsync(chatId).ConfigureAwait(false);
        if (ownLinks.Count == 0)
        {
            var language = PlayerTelegramTexts.GetLanguage(userLanguage);
            return new(chatId, PlayerTelegramTexts.Get(language, "NotLinked", PlayerTelegramTexts.GetAccountPage(settings.SiteUrl, language)));
        }

        if (Types.Any(type => type.Keyword == command))
        {
            if (ownLinks.Count > 1)
            {
                return GetList(chatId, ownLinks, command);
            }

            await this.SetAsync(ownLinks, command, !IsOn(ownLinks[0], command)).ConfigureAwait(false);
        }

        return command == "stop"
            ? await this.StopAsync(chatId, ownLinks).ConfigureAwait(false)
            : this.GetStatus(chatId, ownLinks);
    }

    /// <summary>Does what a pressed button says.</summary>
    /// <param name="chatId">The identifier of the chat.</param>
    /// <param name="userLanguage">The language of Telegram.</param>
    /// <param name="data">The data of the button.</param>
    /// <returns>The answer.</returns>
    public async ValueTask<PlayerTelegramButtonResult> PressAsync(string chatId, string? userLanguage, string data)
    {
        var language = PlayerTelegramTexts.GetLanguage(userLanguage);
        using var permit = this._buttonLimiter.AttemptAcquire(chatId);
        if (!permit.IsAcquired)
        {
            return new(PlayerTelegramTexts.Get(language, "TooFast"), true);
        }

        // Only the accounts of this chat can be meant. The button may be older than the link of the account.
        var parts = data.Split(':', 3);
        var ownLinks = await this.GetOwnLinksAsync(chatId).ConfigureAwait(false);
        var (action, keyword, target) = parts.Length == 3 ? (parts[0], parts[1], parts[2]) : (string.Empty, string.Empty, string.Empty);
        var selected = target == AllAccounts && action is ListOnAction or ListOffAction or UnlinkAction
            ? ownLinks
            : [.. ownLinks.Where(link => link.ExternalUserId == target)];
        var isSwitch = action is AccountOnAction or AccountOffAction or ListOnAction or ListOffAction;
        if (selected.Count == 0 || (isSwitch && Types.All(type => type.Keyword != keyword)))
        {
            return new(PlayerTelegramTexts.Get(language, "OldButton"), true, []);
        }

        var account = selected[0];
        language = GetLanguage(account);
        switch (action)
        {
            case AccountAction:
                return new(GetName(account), Message: new(chatId, PlayerTelegramTexts.Get(language, "Account", GetName(account)), GetAccountButtons(account)));
            case AccountOnAction or AccountOffAction:
                await this.SetAsync(selected, keyword, action == AccountOnAction).ConfigureAwait(false);
                return new(GetSwitchText(language, keyword, action == AccountOnAction), Buttons: GetAccountButtons(account));
            case ListOnAction or ListOffAction:
                await this.SetAsync(selected, keyword, action == ListOnAction).ConfigureAwait(false);
                return new(GetSwitchText(language, keyword, action == ListOnAction), Buttons: GetListButtons(ownLinks, keyword));
            case AskToUnlinkAction:
                var button = new TelegramButton(PlayerTelegramTexts.Get(language, "ButtonUnlinkYes"), CreateData(UnlinkAction, string.Empty, target));
                return new(GetName(account), Message: new(chatId, PlayerTelegramTexts.Get(language, "AskToUnlink", GetName(account)), [button]));
            case UnlinkAction:
                var answer = await this.UnlinkAsync(chatId, ownLinks, selected).ConfigureAwait(false);
                return new(string.Empty, Buttons: [], Message: answer);
            default:
                return new(PlayerTelegramTexts.Get(language, "OldButton"), true, []);
        }
    }

    private static string GetName(AccountExternalLink link) => link.CharacterName ?? "-";

    private static bool IsOn(AccountExternalLink link, string keyword) => link.Notifications.HasFlag(AccountNotificationKeywords.Parse(keyword));

    private static string GetTypeText(string language, string keyword)
        => $"{Types.First(type => type.Keyword == keyword).Icon} {PlayerTelegramTexts.Get(language, "Type_" + keyword)}";

    private static string GetState(string language, bool isOn) => PlayerTelegramTexts.Get(language, isOn ? "On" : "Off");

    private static string GetSwitchText(string language, string keyword, bool isOn) => $"{GetTypeText(language, keyword)}: {GetState(language, isOn)}";

    private static string CreateData(string action, string keyword, string target) => $"{action}:{keyword}:{target}";

    /// <summary>Gets the buttons for everything which can be done with one account.</summary>
    private static IReadOnlyList<TelegramButton> GetAccountButtons(AccountExternalLink link)
    {
        var language = GetLanguage(link);
        return
        [
            .. Types.Select(type => new TelegramButton(
                GetSwitchText(language, type.Keyword, IsOn(link, type.Keyword)),
                CreateData(IsOn(link, type.Keyword) ? AccountOffAction : AccountOnAction, type.Keyword, link.ExternalUserId!))),
            new(PlayerTelegramTexts.Get(language, "ButtonFarm"), PlayerTelegramFarm.CreateAccountData(link)),
            new(PlayerTelegramTexts.Get(language, "ButtonUnlink"), CreateData(AskToUnlinkAction, string.Empty, link.ExternalUserId!)),
        ];
    }

    /// <summary>Gets the message with which a type of messages is turned on or off for each account.</summary>
    private static TelegramMessage GetList(string chatId, IReadOnlyList<AccountExternalLink> ownLinks, string keyword)
    {
        var language = GetLanguage(ownLinks[0]);
        return new(chatId, $"{GetTypeText(language, keyword)}\n\n{PlayerTelegramTexts.Get(language, "ChooseAccountToSwitch")}", GetListButtons(ownLinks, keyword));
    }

    private static IReadOnlyList<TelegramButton> GetListButtons(IReadOnlyList<AccountExternalLink> ownLinks, string keyword)
    {
        var language = GetLanguage(ownLinks[0]);
        var areAllOn = ownLinks.All(link => IsOn(link, keyword));
        return
        [
            .. ownLinks.Take(MaximumEntries).Select(link => new TelegramButton(
                $"👤 {GetName(link)}: {GetState(language, IsOn(link, keyword))}",
                CreateData(IsOn(link, keyword) ? ListOffAction : ListOnAction, keyword, link.ExternalUserId!))),
            new(PlayerTelegramTexts.Get(language, areAllOn ? "ButtonAllOff" : "ButtonAllOn"), CreateData(areAllOn ? ListOffAction : ListOnAction, keyword, AllAccounts)),
        ];
    }

    private async ValueTask<IReadOnlyList<AccountExternalLink>> GetOwnLinksAsync(string chatId)
        => (await links.GetLinksByUserNameAsync(AccountLinkService.TelegramProvider, chatId).ConfigureAwait(false))
            .Where(link => link.ExternalUserId is not null)
            .OrderBy(link => link.CharacterName, StringComparer.Ordinal)
            .ToList();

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
        var answer = PlayerTelegramTexts.Get(language, "Linked", result.CharacterName ?? "-");
        var count = (await this.GetOwnLinksAsync(chatId).ConfigureAwait(false)).Count;
        return count > 1 ? $"{answer}\n\n{PlayerTelegramTexts.Get(language, "LinkedSeveral", count)}" : answer;
    }

    /// <summary>Turns a type of messages on or off for some accounts.</summary>
    private async ValueTask SetAsync(IReadOnlyList<AccountExternalLink> selected, string keyword, bool isOn)
    {
        foreach (var link in selected)
        {
            link.Notifications = await links.SetNotificationAsync(link.AccountId, AccountLinkService.TelegramProvider, AccountNotificationKeywords.Parse(keyword), isOn).ConfigureAwait(false) ?? link.Notifications;
        }
    }

    private async ValueTask<TelegramMessage> StopAsync(string chatId, IReadOnlyList<AccountExternalLink> ownLinks)
    {
        if (ownLinks.Count == 1)
        {
            return await this.UnlinkAsync(chatId, ownLinks, ownLinks).ConfigureAwait(false);
        }

        var language = GetLanguage(ownLinks[0]);
        var buttons = ownLinks.Take(MaximumEntries)
            .Select(link => new TelegramButton($"👤 {GetName(link)}", CreateData(UnlinkAction, string.Empty, link.ExternalUserId!)))
            .Append(new TelegramButton(PlayerTelegramTexts.Get(language, "ButtonAllAccounts"), CreateData(UnlinkAction, string.Empty, AllAccounts)))
            .ToList();
        return new(chatId, PlayerTelegramTexts.Get(language, "ChooseAccountToUnlink"), buttons);
    }

    private async ValueTask<TelegramMessage> UnlinkAsync(string chatId, IReadOnlyList<AccountExternalLink> ownLinks, IReadOnlyList<AccountExternalLink> selected)
    {
        foreach (var link in selected)
        {
            await links.UnlinkAccountAsync(link.AccountId, AccountLinkService.TelegramProvider).ConfigureAwait(false);
        }

        var language = GetLanguage(selected[0]);
        var others = ownLinks.Except(selected).Take(MaximumEntries).Select(GetName).ToList();
        var text = others.Count == 0
            ? PlayerTelegramTexts.Get(language, "Stopped", PlayerTelegramTexts.GetAccountPage(settings.SiteUrl, language))
            : PlayerTelegramTexts.Get(language, "StoppedAccount", GetName(selected[0]), string.Join(", ", others));
        return new(chatId, text);
    }

    private TelegramMessage GetStatus(string chatId, IReadOnlyList<AccountExternalLink> ownLinks)
    {
        var language = GetLanguage(ownLinks[0]);
        var page = PlayerTelegramTexts.GetAccountPage(settings.SiteUrl, language);
        if (ownLinks.Count == 1)
        {
            return new(chatId, PlayerTelegramTexts.Get(language, "Status", GetName(ownLinks[0]), page), GetAccountButtons(ownLinks[0]));
        }

        var shown = ownLinks.Take(MaximumEntries).ToList();
        var accounts = shown.Select(link => $"👤 {GetName(link)}: {string.Join("  ", Types.Select(type => $"{type.Icon} {(IsOn(link, type.Keyword) ? "✅" : "❌")}"))}");
        var legend = string.Join("\n", Types.Select(type => GetTypeText(language, type.Keyword)));
        return new(
            chatId,
            PlayerTelegramTexts.Get(language, "StatusOfSeveral", string.Join("\n", accounts), legend, page),
            [.. shown.Select(link => new TelegramButton($"⚙️ {GetName(link)}", CreateData(AccountAction, string.Empty, link.ExternalUserId!)))]);
    }
}
