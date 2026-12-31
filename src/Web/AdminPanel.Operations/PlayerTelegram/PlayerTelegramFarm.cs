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

    /// <summary>The characters which are shown by the <see cref="Command"/>. Each one has its own message.</summary>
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
    /// <param name="language">The language.</param>
    /// <param name="info">What the game server knows about the character.</param>
    /// <returns>The text; empty, if it's unlocked.</returns>
    public string GetOffer(string language, FarmReturnInfo info)
        => info.IsUnlocked
            ? string.Empty
            : "\n\n" + (info.FreeReturnsLeft > 0
                ? PlayerTelegramTexts.Get(language, "FreeReturnsLeft", info.FreeReturnsLeft)
                : PlayerTelegramTexts.Get(language, "Reason_NotUnlocked"));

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

        var messages = new List<(DateTime HuntedAt, TelegramMessage Message)>();
        foreach (var link in ownLinks)
        {
            var language = PlayerTelegramCommands.GetLanguage(link);
            foreach (var info in (await this.GetInfosAsync(link.AccountId).ConfigureAwait(false)).Infos.Where(info => info.Places.Count > 0))
            {
                var state = PlayerTelegramTexts.Get(language, $"State_{info.State}", info.MapName ?? "-");
                var hint = info.Places.Any(place => place.Number != FarmReturnPlace.LastPlaceNumber) ? string.Empty : "\n\n" + PlayerTelegramTexts.Get(language, "SaveHint");
                messages.Add((info.SeenAtUtc, new(chatId, $"👤 {info.CharacterName}\n{state}{this.GetOffer(language, info)}{hint}", this.GetButtons(language, info))));
            }
        }

        return messages.Count == 0
            ? [new(chatId, PlayerTelegramTexts.Get(PlayerTelegramCommands.GetLanguage(ownLinks[0]), "NoPlaces"))]
            : [.. messages.OrderByDescending(entry => entry.HuntedAt).Take(MaximumCharacters).Select(entry => entry.Message)];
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
            _ => new(PlayerTelegramTexts.Get(language, "OldButton"), true, []),
        };
    }

    private static string CreateData(string action, int number, string characterName)
        => string.Create(CultureInfo.InvariantCulture, $"{action}:{number}:{characterName}");

    private static bool IsSamePlace(FarmReturnPlace left, FarmReturnPlace right)
        => (left.MapName, left.X, left.Y) == (right.MapName, right.X, right.Y);

    private static bool IsSame(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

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
            return new(GetReason(language, FarmReturnResult.NotUnlocked, 0), true);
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
