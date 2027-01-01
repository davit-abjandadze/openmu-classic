// <copyright file="PlayerTelegramFarm.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;

using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.AccountLinking;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;

/// <summary>
/// The buttons of the Telegram bot, with which players send their characters back to their hunting grounds.
/// </summary>
/// <remarks>
/// A button can only do that, and only with a character of an account which is linked to the chat. The game server decides whether
/// it's possible. The final result comes as <see cref="CharacterReturnedToFarmEvent"/>.
/// </remarks>
/// <param name="links">The service which links the accounts.</param>
/// <param name="createContext">Creates a persistence context.</param>
/// <param name="servers">The servers.</param>
/// <param name="settings">The settings.</param>
internal sealed class PlayerTelegramFarm(AccountLinkService links, Func<IPlayerContext> createContext, IServerProvider servers, PlayerTelegramSettings settings)
{
    /// <summary>The command which shows where the characters are.</summary>
    public const string Command = "farm";

    private const string GoAction = "go";
    private const string MoveAction = "mv";
    private const string AutomaticAction = "au";

    /// <summary>Shows the places of one character.</summary>
    private const string CharacterAction = "ch";

    /// <summary>Shows the characters of one account.</summary>
    private const string AccountAction = "fa";

    /// <summary>The characters which are shown with their own messages by the <see cref="Command"/>. If there are more, one has to be chosen.</summary>
    private const int MaximumCharacters = 5;

    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(
        chatId => RateLimitPartition.GetFixedWindowLimiter(chatId, _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));

    /// <summary>Gets the reason why a character can't go to a place.</summary>
    /// <param name="language">The language.</param>
    /// <param name="result">The result.</param>
    /// <param name="value">The value of the result.</param>
    /// <returns>The text.</returns>
    public static string GetReason(string language, FarmReturnResult result, int value)
        => PlayerTelegramTexts.Get(language, $"Reason_{result}", value.ToString("#,0", CultureInfo.InvariantCulture));

    /// <summary>Creates the data of a button which shows the characters of one account.</summary>
    /// <param name="link">The link of the account.</param>
    /// <returns>The data.</returns>
    public static string CreateAccountData(AccountExternalLink link) => CreateData(AccountAction, 0, link.ExternalUserId!);

    /// <summary>Gets what the game server knows about a character.</summary>
    /// <param name="accountId">The identifier of its account.</param>
    /// <param name="characterName">The name of the character.</param>
    /// <returns>The information; or <c>null</c>, if there is none.</returns>
    public async ValueTask<FarmReturnInfo?> GetInfoAsync(Guid accountId, string characterName)
        => (await this.GetInfosAsync(accountId).ConfigureAwait(false)).Infos.FirstOrDefault(info => IsSame(info.CharacterName, characterName));

    /// <summary>Gets the buttons for a character.</summary>
    /// <param name="language">The language.</param>
    /// <param name="info">What the game server knows about the character.</param>
    /// <returns>The buttons; empty, if there is no place to which it can be sent.</returns>
    public IReadOnlyList<TelegramButton> GetButtons(string language, FarmReturnInfo info)
    {
        if (info.Places.Count == 0)
        {
            return [];
        }

        var buttons = new List<TelegramButton>();
        var placeIcon = info.IsUnlocked || info.FreeReturnsLeft > 0 ? "📍" : "🔒";
        var lastPlace = info.Places.FirstOrDefault(place => place.Number == FarmReturnPlace.LastPlaceNumber);
        foreach (var place in info.Places)
        {
            // A character which was sent to a saved place hunts exactly there, so it would have two buttons for the same place.
            var isLastPlace = place.Number == FarmReturnPlace.LastPlaceNumber;
            var savedPlace = isLastPlace ? info.Places.FirstOrDefault(other => other != place && IsSamePlace(other, place)) ?? place : place;
            if (!isLastPlace && lastPlace is not null && IsSamePlace(place, lastPlace))
            {
                continue;
            }

            var name = savedPlace.Name == savedPlace.MapName ? savedPlace.Name : $"{savedPlace.Name} – {savedPlace.MapName}";
            name = isLastPlace ? PlayerTelegramTexts.Get(language, "ButtonLastPlace", name) : name;
            buttons.Add(new($"{placeIcon} {name} ({place.X}, {place.Y})", CreateData(GoAction, place.Number, info.CharacterName)));
        }

        buttons.Add(new(
            info.IsUnlocked
                ? PlayerTelegramTexts.Get(language, info.IsAutomatic ? "ButtonAutomaticOn" : "ButtonAutomaticOff")
                : "🔒 " + PlayerTelegramTexts.Get(language, "ButtonAutomatic"),
            CreateData(AutomaticAction, info.IsAutomatic ? 0 : 1, info.CharacterName)));
        if (!info.IsUnlocked && this.GetPublicAccountPage(language) is { } page)
        {
            buttons.Add(new(PlayerTelegramTexts.Get(language, "ButtonUnlock"), Url: page));
        }

        return buttons;
    }

    /// <summary>Gets the text about the price for an account which didn't unlock it.</summary>
    /// <param name="link">The link of the account.</param>
    /// <param name="info">What the game server knows about the character.</param>
    /// <returns>The text; empty, if it's unlocked.</returns>
    public async ValueTask<string> GetOfferAsync(AccountExternalLink link, FarmReturnInfo info)
    {
        if (info.IsUnlocked)
        {
            return string.Empty;
        }

        var language = PlayerTelegramCommands.GetLanguage(link);
        var offer = "\n\n" + (info.FreeReturnsLeft > 0
            ? PlayerTelegramTexts.Get(language, "FreeReturnsLeft", info.FreeReturnsLeft)
            : PlayerTelegramTexts.Get(language, "Reason_NotUnlocked"));

        // The website sells it to the account which is signed in there. That may be another one of the same player.
        return (await this.GetOwnLinksAsync(link.ExternalUserName!).ConfigureAwait(false)).Count > 1
            ? $"{offer}\n{PlayerTelegramTexts.Get(language, "UnlockPerAccount", info.CharacterName)}"
            : offer;
    }

    /// <summary>Shows where the characters of a chat are, with the buttons for each one.</summary>
    /// <param name="chatId">The identifier of the chat.</param>
    /// <returns>The messages; empty, if no account is linked to the chat.</returns>
    public async ValueTask<IReadOnlyList<TelegramMessage>> GetStatusAsync(string chatId)
    {
        var ownLinks = await this.GetOwnLinksAsync(chatId).ConfigureAwait(false);
        if (ownLinks.Count == 0)
        {
            return [];
        }

        var characters = await this.GetHuntersAsync(ownLinks).ConfigureAwait(false);
        if (characters.Count is 0 or > MaximumCharacters)
        {
            return [GetOverview(chatId, ownLinks[0], characters)];
        }

        var messages = new List<TelegramMessage>();
        foreach (var (link, info) in characters)
        {
            messages.Add(await this.GetCharacterMessageAsync(chatId, link, info).ConfigureAwait(false));
        }

        return messages;
    }

    /// <summary>Does what a pressed button says.</summary>
    /// <param name="chatId">The identifier of the chat.</param>
    /// <param name="userLanguage">The language of Telegram.</param>
    /// <param name="data">The data of the button.</param>
    /// <returns>The answer.</returns>
    public async ValueTask<PlayerTelegramButtonResult> PressAsync(string chatId, string? userLanguage, string data)
    {
        var language = PlayerTelegramTexts.GetLanguage(userLanguage);
        using var permit = this._limiter.AttemptAcquire(chatId);
        if (!permit.IsAcquired)
        {
            return new(PlayerTelegramTexts.Get(language, "TooFast"), true);
        }

        var parts = data.Split(':', 3);
        if (parts.Length != 3 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            return new(PlayerTelegramTexts.Get(language, "OldButton"), true, []);
        }

        if (parts[0] == AccountAction)
        {
            return await this.ShowAccountAsync(chatId, language, parts[2]).ConfigureAwait(false);
        }

        // The message may be older than the link, or the character got another name or owner in the meantime.
        var characterName = parts[2];
        if (await this.FindOwnLinkAsync(chatId, characterName).ConfigureAwait(false) is not { } link)
        {
            return new(PlayerTelegramTexts.Get(language, "OldButton"), true, []);
        }

        language = PlayerTelegramCommands.GetLanguage(link);
        var (loginName, server, infos) = await this.GetInfosAsync(link.AccountId).ConfigureAwait(false);
        if (server is null || infos.FirstOrDefault(info => IsSame(info.CharacterName, characterName)) is not { } character)
        {
            return new(PlayerTelegramTexts.Get(language, "Reason_Failed"), true);
        }

        return parts[0] switch
        {
            GoAction => await this.ReturnAsync(chatId, language, server, loginName, character, number, false).ConfigureAwait(false),
            MoveAction => await this.ReturnAsync(chatId, language, server, loginName, character, number, true).ConfigureAwait(false),
            AutomaticAction => await this.SetAutomaticAsync(language, server, loginName, character, number != 0).ConfigureAwait(false),
            CharacterAction => new(character.CharacterName, Message: await this.GetCharacterMessageAsync(chatId, link, character).ConfigureAwait(false)),
            _ => new(PlayerTelegramTexts.Get(language, "OldButton"), true, []),
        };
    }

    private static string CreateData(string action, int number, string characterName)
        => string.Create(CultureInfo.InvariantCulture, $"{action}:{number}:{characterName}");

    private static bool IsSamePlace(FarmReturnPlace left, FarmReturnPlace right)
        => (left.MapName, left.X, left.Y) == (right.MapName, right.X, right.Y);

    private static bool IsSame(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static string GetState(string language, FarmReturnInfo info) => PlayerTelegramTexts.Get(language, $"State_{info.State}", info.MapName ?? "-");

    /// <summary>Gets the message with a button for each character.</summary>
    private static TelegramMessage GetOverview(string chatId, AccountExternalLink firstLink, IReadOnlyList<(AccountExternalLink Link, FarmReturnInfo Info)> characters)
    {
        var language = PlayerTelegramCommands.GetLanguage(firstLink);
        if (characters.Count == 0)
        {
            return new(chatId, PlayerTelegramTexts.Get(language, "NoPlaces"));
        }

        var buttons = characters.Take(PlayerTelegramCommands.MaximumEntries).Select(character => CreateButton(character.Info)).ToList();
        return new(chatId, PlayerTelegramTexts.Get(language, "ChooseCharacter"), buttons);

        TelegramButton CreateButton(FarmReturnInfo info)
        {
            var automatic = info is { IsUnlocked: true, IsAutomatic: true } ? " · 🔁" : string.Empty;
            return new($"{info.CharacterName} · {GetState(language, info)}{automatic}", CreateData(CharacterAction, 0, info.CharacterName));
        }
    }

    /// <summary>Gets the characters which hunted already, the last one first.</summary>
    private async ValueTask<IReadOnlyList<(AccountExternalLink Link, FarmReturnInfo Info)>> GetHuntersAsync(IReadOnlyList<AccountExternalLink> ownLinks)
    {
        var characters = new List<(AccountExternalLink Link, FarmReturnInfo Info)>();
        foreach (var link in ownLinks)
        {
            characters.AddRange((await this.GetInfosAsync(link.AccountId).ConfigureAwait(false)).Infos.Where(info => info.Places.Count > 0).Select(info => (link, info)));
        }

        return [.. characters.OrderByDescending(character => character.Info.SeenAtUtc)];
    }

    /// <summary>Gets the message with the buttons for one character.</summary>
    private async ValueTask<TelegramMessage> GetCharacterMessageAsync(string chatId, AccountExternalLink link, FarmReturnInfo info)
    {
        var language = PlayerTelegramCommands.GetLanguage(link);
        var offer = await this.GetOfferAsync(link, info).ConfigureAwait(false);
        var hint = info.Places.Any(place => place.Number != FarmReturnPlace.LastPlaceNumber) ? string.Empty : "\n\n" + PlayerTelegramTexts.Get(language, "SaveHint");
        return new(chatId, $"👤 {info.CharacterName}\n{GetState(language, info)}{offer}{hint}", this.GetButtons(language, info));
    }

    private async ValueTask<PlayerTelegramButtonResult> ShowAccountAsync(string chatId, string language, string linkId)
    {
        if ((await this.GetOwnLinksAsync(chatId).ConfigureAwait(false)).FirstOrDefault(link => link.ExternalUserId == linkId) is not { } account)
        {
            return new(PlayerTelegramTexts.Get(language, "OldButton"), true, []);
        }

        var characters = await this.GetHuntersAsync([account]).ConfigureAwait(false);
        var message = characters.Count == 1
            ? await this.GetCharacterMessageAsync(chatId, account, characters[0].Info).ConfigureAwait(false)
            : GetOverview(chatId, account, characters);
        return new(string.Empty, Message: message);
    }

    private async ValueTask<PlayerTelegramButtonResult> ReturnAsync(string chatId, string language, IGameServer server, string loginName, FarmReturnInfo character, int placeNumber, bool evenIfHunting)
    {
        var answer = await server.ReturnToFarmAsync(loginName, character.CharacterName, placeNumber, evenIfHunting).ConfigureAwait(false);
        switch (answer.Result)
        {
            case FarmReturnResult.Accepted:
                return new(
                    answer.Value > 0 ? PlayerTelegramTexts.Get(language, "LeavesIn", answer.Value) : PlayerTelegramTexts.Get(language, "OnTheWay"),
                    Buttons: []);
            case FarmReturnResult.AlreadyHunting:
                var question = PlayerTelegramTexts.Get(language, "MoveAnyway", character.CharacterName, character.MapName ?? "-");
                var button = new TelegramButton(PlayerTelegramTexts.Get(language, "ButtonMoveAnyway"), CreateData(MoveAction, placeNumber, character.CharacterName));
                return new(GetReason(language, answer.Result, answer.Value), Message: new(chatId, question, [button]));
            default:
                return new(GetReason(language, answer.Result, answer.Value), true);
        }
    }

    private async ValueTask<PlayerTelegramButtonResult> SetAutomaticAsync(string language, IGameServer server, string loginName, FarmReturnInfo character, bool isOn)
    {
        if (!await server.SetAutomaticFarmReturnAsync(loginName, character.CharacterName, isOn).ConfigureAwait(false))
        {
            return new(PlayerTelegramTexts.Get(language, "AutomaticLocked", character.CharacterName), true);
        }

        return new(
            PlayerTelegramTexts.Get(language, isOn ? "AutomaticIsOn" : "AutomaticIsOff", character.CharacterName),
            isOn,
            this.GetButtons(language, character with { IsAutomatic = isOn }));
    }

    private async ValueTask<IReadOnlyList<AccountExternalLink>> GetOwnLinksAsync(string chatId)
        => [.. (await links.GetLinksByUserNameAsync(AccountLinkService.TelegramProvider, chatId).ConfigureAwait(false)).Where(link => link.ExternalUserId is not null)];

    private async ValueTask<AccountExternalLink?> FindOwnLinkAsync(string chatId, string characterName)
    {
        using var context = createContext();
        var accountId = await context.GetAccountIdByCharacterNameAsync(characterName).ConfigureAwait(false);
        return accountId is null
            ? null
            : (await this.GetOwnLinksAsync(chatId).ConfigureAwait(false)).FirstOrDefault(link => link.AccountId == accountId);
    }

    /// <summary>Gets what the game server of an account knows about its characters.</summary>
    private async ValueTask<(string LoginName, IGameServer? Server, IReadOnlyList<FarmReturnInfo> Infos)> GetInfosAsync(Guid accountId)
    {
        string loginName;
        using (var context = createContext())
        {
            if (await context.GetAccountLoginAsync(accountId).ConfigureAwait(false) is not { } login)
            {
                return (string.Empty, null, []);
            }

            loginName = login.LoginName;
        }

        // Each game server knows the places, but only the one on which the account was last knows what the characters do.
        (string LoginName, IGameServer? Server, IReadOnlyList<FarmReturnInfo> Infos) result = (loginName, null, []);
        foreach (var server in servers.Servers.OfType<IGameServer>().Where(server => server.ServerState == ServerState.Started).ToList())
        {
            var infos = await server.GetFarmReturnInfosAsync(loginName).ConfigureAwait(false);
            if (infos.Count == 0)
            {
                continue;
            }

            result = (loginName, server, infos);
            if (infos[0].ServerId == server.Id)
            {
                break;
            }
        }

        return result;
    }

    /// <summary>Gets the address of the account page, if Telegram accepts it for a button. It refuses the ones of a local test.</summary>
    private string? GetPublicAccountPage(string language)
        => Uri.TryCreate(PlayerTelegramTexts.GetAccountPage(settings.SiteUrl, language), UriKind.Absolute, out var page)
            && (page.Scheme is "http" or "https")
            && page.Host.Contains('.', StringComparison.Ordinal)
            && !IPAddress.TryParse(page.Host, out _)
                ? page.ToString()
                : null;
}
