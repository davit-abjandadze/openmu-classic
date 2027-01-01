namespace OldMu.Site;

using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

/// <summary>The result of an account creation.</summary>
public enum CreateAccountResult
{
    /// <summary>The account was created.</summary>
    Created,

    /// <summary>The login name is already taken.</summary>
    Taken,

    /// <summary>The server refused the login name or password.</summary>
    Invalid,

    /// <summary>The server couldn't be reached or refused the API key.</summary>
    Unavailable,
}

/// <summary>The result of a password change.</summary>
public enum ChangePasswordResult
{
    /// <summary>The password was changed.</summary>
    Changed,

    /// <summary>The login or the current password is wrong.</summary>
    WrongPassword,

    /// <summary>The account is logged in to the game.</summary>
    Online,

    /// <summary>The account is privileged (e.g. a game master); only an administrator can change its password.</summary>
    NotAllowed,

    /// <summary>The server couldn't be reached or refused the API key.</summary>
    Unavailable,
}

/// <summary>The result of asking for the account of a player.</summary>
public enum OwnAccountResult
{
    /// <summary>The server answered.</summary>
    Ok,

    /// <summary>The login or the password is wrong, or the stamp of the session isn't valid anymore.</summary>
    WrongPassword,

    /// <summary>The account is privileged (e.g. a game master), so it can't be opened on the site.</summary>
    NotAllowed,

    /// <summary>The server couldn't be reached, is too old or refused the API key.</summary>
    Unavailable,
}

/// <summary>The result of something with the letters to players.</summary>
public enum AccountMailResult
{
    /// <summary>It's done.</summary>
    Ok,

    /// <summary>The password is wrong, or the link of the letter isn't valid anymore.</summary>
    Refused,

    /// <summary>The new password is the same as the login.</summary>
    PasswordIsLogin,

    /// <summary>The account is in the game, or too many letters were sent.</summary>
    Conflict,

    /// <summary>The account is privileged (e.g. a game master), so it can't be changed on the site.</summary>
    NotAllowed,

    /// <summary>The server couldn't be reached, is too old, can't send letters or refused the API key.</summary>
    Unavailable,
}

/// <summary>The result of giving the reward of a donation.</summary>
public enum RewardStatus
{
    /// <summary>The reward was given.</summary>
    Granted,

    /// <summary>The account is online; try again later.</summary>
    Online,

    /// <summary>The server refused it, e.g. because the character doesn't exist anymore.</summary>
    Refused,

    /// <summary>Nothing was given, because the server couldn't be reached or doesn't allow it; try again later.</summary>
    Unavailable,

    /// <summary>The request was sent, but no clear answer came back; it may have been given.</summary>
    Uncertain,
}

/// <summary>The result of giving the reward of a donation.</summary>
/// <param name="Status">The status.</param>
/// <param name="Error">The problem, if any.</param>
/// <param name="LoginName">The account which got the reward.</param>
/// <param name="VipUntil">The new end of the VIP status (UTC), for a VIP reward.</param>
/// <param name="InventoryExtensions">The inventory extensions of the character, for a Magic Backpack reward.</param>
/// <param name="LegendUntil">The new end of the Legend status (UTC), for a Legend reward.</param>
/// <param name="PveUntil">The new end of the PvE buff (UTC), for a reward with it.</param>
/// <param name="CharacterClass">The class which the character has now, for a class change.</param>
public sealed record RewardResult(RewardStatus Status, string? Error, string? LoginName = null, DateTime? VipUntil = null, int? InventoryExtensions = null, DateTime? LegendUntil = null, string? CharacterClass = null, DateTime? PveUntil = null);

/// <summary>A character which the server found.</summary>
/// <param name="Name">The exact name.</param>
/// <param name="FreeInventoryExtensions">How many more inventory extensions it can get.</param>
public sealed record FoundCharacter(string Name, int FreeInventoryExtensions);

/// <summary>The state of the game server.</summary>
/// <param name="Online">Whether the server runs.</param>
/// <param name="Players">The number of logged in players.</param>
/// <param name="Names">The names of the online characters.</param>
public sealed record ServerStatus(bool Online, int Players, IReadOnlySet<string> Names)
{
    /// <summary>Gets the status of a server which can't be reached.</summary>
    public static ServerStatus Offline { get; } = new(false, 0, new HashSet<string>());
}

/// <summary>
/// Talks to the admin panel API of the game server: <c>POST api/accounts</c>, <c>GET api/status</c>, <c>GET api/rankings</c> and others.
/// </summary>
public sealed partial class GameServerApi
{
    /// <summary>The path of the ranking of the characters which are in the game right now.</summary>
    public const string OnlineRankingPath = "characters/online?limit=100";

    /// <summary>The path of the guild list for <see cref="GetRankingAsync"/>.</summary>
    public const string GuildRankingPath = "guilds?limit=100";

    private static readonly TimeSpan StatusCacheDuration = TimeSpan.FromSeconds(30);

    /// <summary>The rankings change slowly and their queries are expensive.</summary>
    private static readonly TimeSpan RankingCacheDuration = TimeSpan.FromMinutes(2);

    private static readonly ConcurrentDictionary<string, (DateTime Time, JsonArray? Entries)> RankingCache = new();

    /// <summary>The guide information only changes when the configuration does.</summary>
    private static readonly TimeSpan GuideCacheDuration = TimeSpan.FromMinutes(10);

    private static readonly ConcurrentDictionary<string, (DateTime Time, string? Json)> GuideCache = new();

    private readonly HttpClient _client;
    private readonly IOptionsMonitor<SiteOptions> _options;
    private readonly ILogger<GameServerApi> _logger;
    private static (DateTime Time, ServerStatus Status)? cachedStatus;

    /// <summary>Initializes a new instance of the <see cref="GameServerApi"/> class.</summary>
    /// <param name="client">The http client.</param>
    /// <param name="options">The site options.</param>
    /// <param name="logger">The logger.</param>
    public GameServerApi(HttpClient client, IOptionsMonitor<SiteOptions> options, ILogger<GameServerApi> logger)
    {
        this._client = client;
        this._options = options;
        this._logger = logger;
    }

    /// <summary>Creates an account.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="password">The password.</param>
    /// <param name="email">The e-mail address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<CreateAccountResult> CreateAccountAsync(string loginName, string password, string email, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(this._options.CurrentValue.ApiKey))
        {
            this._logger.LogError("Site:ApiKey is not set, so no account can be created.");
            return CreateAccountResult.Unavailable;
        }

        try
        {
            using var request = this.CreateRequest(HttpMethod.Post, "api/accounts");
            // A string content has a known length; JsonContent would be sent chunked.
            request.Content = new StringContent(JsonSerializer.Serialize(new { loginName, password, eMail = email }), System.Text.Encoding.UTF8, "application/json");
            using var response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            switch (response.StatusCode)
            {
                case HttpStatusCode.Created:
                case HttpStatusCode.OK:
                    return CreateAccountResult.Created;
                case HttpStatusCode.Conflict:
                    return CreateAccountResult.Taken;
                case HttpStatusCode.BadRequest:
                    return CreateAccountResult.Invalid;
                default:
                    this._logger.LogError("Account creation failed with {Status}: {Body}", (int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                    return CreateAccountResult.Unavailable;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            this._logger.LogError(ex, "The game server API is not reachable.");
            return CreateAccountResult.Unavailable;
        }
    }

    /// <summary>Changes the password of an account, whose owner gave the current one.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="currentPassword">The current password.</param>
    /// <param name="newPassword">The new password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<ChangePasswordResult> ChangePasswordAsync(string loginName, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        try
        {
            using var request = this.CreateRequest(HttpMethod.Post, "api/accounts/" + Uri.EscapeDataString(loginName) + "/password/change");
            request.Content = new StringContent(JsonSerializer.Serialize(new { currentPassword, newPassword }), System.Text.Encoding.UTF8, "application/json");
            using var response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                    return ChangePasswordResult.Changed;
                case HttpStatusCode.BadRequest:
                    return ChangePasswordResult.WrongPassword;
                case HttpStatusCode.Conflict:
                    return ChangePasswordResult.Online;
                case HttpStatusCode.Forbidden when (await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)).Contains("administrator", StringComparison.Ordinal):
                    return ChangePasswordResult.NotAllowed;
                default:
                    this._logger.LogError("Password change failed with {Status}.", (int)response.StatusCode);
                    return ChangePasswordResult.Unavailable;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            this._logger.LogError(ex, "The game server API is not reachable.");
            return ChangePasswordResult.Unavailable;
        }
    }

    /// <summary>Checks the password of a player.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="password">The password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result, and the login name and the stamp for <see cref="GetOwnAccountAsync"/>.</returns>
    public async Task<(OwnAccountResult Result, string? LoginName, string? Stamp)> SignInAsync(string loginName, string password, CancellationToken cancellationToken)
    {
        var (result, node) = await this.PostOwnAccountAsync(loginName, "/session", new { password }, cancellationToken).ConfigureAwait(false);
        return (string?)node?["loginName"] is { Length: > 0 } name && (string?)node["stamp"] is { Length: > 0 } stamp
            ? (result, name, stamp)
            : (result == OwnAccountResult.Ok ? OwnAccountResult.Unavailable : result, null, null);
    }

    /// <summary>Gets the account of a signed in player.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result and the account.</returns>
    public Task<(OwnAccountResult Result, JsonNode? Account)> GetOwnAccountAsync(string loginName, string stamp, CancellationToken cancellationToken)
        => this.PostOwnAccountAsync(loginName, string.Empty, new { stamp }, cancellationToken);

    /// <summary>Logs the account of a signed in player out of the game.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result, and whether the account was in the game.</returns>
    public async Task<(OwnAccountResult Result, bool LoggedOut)> LogOutOfGameAsync(string loginName, string stamp, CancellationToken cancellationToken)
    {
        var (result, node) = await this.PostOwnAccountAsync(loginName, "/game-logout", new { stamp }, cancellationToken).ConfigureAwait(false);
        return (result, (bool?)node?["loggedOut"] ?? false);
    }

    /// <summary>Moves a character of a signed in player to the town Lorencia.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="character">The name of the character.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result, and the status: <c>moved</c>, <c>moved_offline</c>, <c>busy</c> or <c>other_character</c>.</returns>
    public async Task<(OwnAccountResult Result, string? Status)> MoveCharacterToTownAsync(string loginName, string stamp, string character, CancellationToken cancellationToken)
    {
        var (result, node) = await this.PostOwnAccountAsync(loginName, "/character-to-town", new { stamp, character }, cancellationToken).ConfigureAwait(false);
        return (result, (string?)node?["status"]);
    }

    /// <summary>Creates the one-time code with which a player links a Discord user to the account.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="password">The password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result, the code and the minutes in which it has to be used.</returns>
    public async Task<(OwnAccountResult Result, string? Code, int Minutes)> CreateDiscordCodeAsync(string loginName, string password, CancellationToken cancellationToken)
    {
        var (result, node) = await this.PostOwnAccountAsync(loginName, "/discord-code", new { password }, cancellationToken).ConfigureAwait(false);
        return (result, (string?)node?["code"], (int?)node?["validMinutes"] ?? 0);
    }

    /// <summary>Creates the link to the Telegram bot which writes to a signed in player about the own characters.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="language">The language of the page, for the messages.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result, and the link with the name of the bot, the message for it and the minutes in which it has to be used.</returns>
    public Task<(OwnAccountResult Result, JsonNode? Link)> CreateTelegramLinkAsync(string loginName, string stamp, string? language, CancellationToken cancellationToken)
        => this.PostOwnAccountAsync(loginName, "/telegram-link", new { stamp, language }, cancellationToken);

    /// <summary>Ends the messages in Telegram about the characters of a signed in player.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<OwnAccountResult> UnlinkTelegramAsync(string loginName, string stamp, CancellationToken cancellationToken)
        => (await this.PostOwnAccountAsync(loginName, "/telegram-unlink", new { stamp }, cancellationToken).ConfigureAwait(false)).Result;

    /// <summary>Turns messages about the characters of a signed in player on or off.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="service">The service: <c>discord</c> or <c>telegram</c>.</param>
    /// <param name="type">The type of the messages: <c>death</c>, <c>restart</c> or <c>level</c>.</param>
    /// <param name="enabled">The new state.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<OwnAccountResult> SetNotificationAsync(string loginName, string stamp, string service, string type, bool enabled, CancellationToken cancellationToken)
        => (await this.PostOwnAccountAsync(loginName, "/notifications", new { stamp, service, type, enabled }, cancellationToken).ConfigureAwait(false)).Result;

    /// <summary>Lets the server send a letter with which a player confirms the e-mail address.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="password">The password.</param>
    /// <param name="email">The address.</param>
    /// <param name="language">The language of the page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result, and whether the address is confirmed already.</returns>
    public async Task<(AccountMailResult Result, bool IsConfirmed)> SendEmailConfirmationAsync(string loginName, string password, string email, string? language, CancellationToken cancellationToken)
    {
        var (result, node) = await this.PostAccountMailAsync(Uri.EscapeDataString(loginName) + "/own/email", new { password, eMail = email, language }, cancellationToken).ConfigureAwait(false);
        return (result, (string?)node?["status"] == "confirmed");
    }

    /// <summary>Confirms an address with the link of a letter.</summary>
    /// <param name="token">The token of the link.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result and the login name.</returns>
    public async Task<(AccountMailResult Result, string? LoginName)> ConfirmEmailAsync(string token, CancellationToken cancellationToken)
    {
        var (result, node) = await this.PostAccountMailAsync("email-confirmation", new { token }, cancellationToken).ConfigureAwait(false);
        return (result, (string?)node?["loginName"]);
    }

    /// <summary>Lets the server send a letter with the link for a new password, if there is such an account with a confirmed address.</summary>
    /// <param name="account">The login name or the address.</param>
    /// <param name="language">The language of the page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result; it doesn't tell whether there is such an account.</returns>
    public async Task<AccountMailResult> RequestRecoveryAsync(string account, string? language, CancellationToken cancellationToken)
        => (await this.PostAccountMailAsync("recovery", new { account, language }, cancellationToken).ConfigureAwait(false)).Result;

    /// <summary>Sets a new password with the link of a letter.</summary>
    /// <param name="token">The token of the link.</param>
    /// <param name="newPassword">The new password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result and the login name.</returns>
    public async Task<(AccountMailResult Result, string? LoginName)> RecoverPasswordAsync(string token, string newPassword, CancellationToken cancellationToken)
    {
        var (result, node) = await this.PostAccountMailAsync("recovery/password", new { token, newPassword }, cancellationToken).ConfigureAwait(false);
        return (result, (string?)node?["loginName"]);
    }

    /// <summary>Gets whether the server is online and who is logged in; cached for a while.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The status, with the names of the online characters.</returns>
    public async Task<ServerStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        if (cachedStatus is { } cached && DateTime.UtcNow - cached.Time < StatusCacheDuration)
        {
            return cached.Status;
        }

        var status = ServerStatus.Offline;
        try
        {
            using var request = this.CreateRequest(HttpMethod.Get, "api/status");
            using var response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                // The server serializes the object to a string first, so the body is a JSON string with JSON inside.
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                var root = document.RootElement;
                using var inner = root.ValueKind == JsonValueKind.String ? JsonDocument.Parse(root.GetString()!) : null;
                var data = inner?.RootElement ?? root;
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (data.TryGetProperty("playersList", out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    foreach (var name in list.EnumerateArray())
                    {
                        if (name.GetString() is { Length: > 0 } text)
                        {
                            names.Add(text);
                        }
                    }
                }

                status = new ServerStatus(true, data.TryGetProperty("players", out var players) ? players.GetInt32() : names.Count, names);
            }
            else
            {
                // The API answers, so the server runs; the key may just lack the viewer role.
                status = ServerStatus.Offline with { Online = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden };
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            this._logger.LogDebug(ex, "Status request failed.");
        }

        cachedStatus = (DateTime.UtcNow, status);
        return status;
    }

    /// <summary>Gets a ranking of the server API (<c>api/rankings/...</c>); cached for a while.</summary>
    /// <param name="path">The path below <c>api/rankings/</c>, with its query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The <c>entries</c> of the ranking; <c>null</c> if the server couldn't deliver it.</returns>
    public async Task<JsonArray?> GetRankingAsync(string path, CancellationToken cancellationToken)
    {
        // Who is online changes quickly, and the server doesn't need the expensive query for it.
        var cacheDuration = path == OnlineRankingPath ? StatusCacheDuration : RankingCacheDuration;
        if (RankingCache.TryGetValue(path, out var cached) && DateTime.UtcNow - cached.Time < cacheDuration)
        {
            return cached.Entries;
        }

        try
        {
            using var request = this.CreateRequest(HttpMethod.Get, "api/rankings/" + path);
            using var response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                this._logger.LogWarning("Ranking {Path} failed with {Status}.", path, (int)response.StatusCode);
                return cached.Entries;
            }

            var node = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            var entries = node?["entries"] as JsonArray ?? [];
            RankingCache[path] = (DateTime.UtcNow, entries);
            return entries;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            this._logger.LogWarning(ex, "Ranking {Path} failed.", path);
            return cached.Entries;
        }
    }

    /// <summary>Gets guide information of the server API (<c>api/guide/...</c>) as JSON text; cached for a while.</summary>
    /// <param name="path">The path below <c>api/guide/</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The JSON text; <c>null</c> if the server couldn't deliver it and nothing is cached.</returns>
    public async Task<string?> GetGuideAsync(string path, CancellationToken cancellationToken)
    {
        if (GuideCache.TryGetValue(path, out var cached) && DateTime.UtcNow - cached.Time < GuideCacheDuration)
        {
            return cached.Json;
        }

        try
        {
            using var request = this.CreateRequest(HttpMethod.Get, "api/guide/" + path);
            using var response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                this._logger.LogWarning("Guide {Path} failed with {Status}.", path, (int)response.StatusCode);
                return cached.Json;
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            GuideCache[path] = (DateTime.UtcNow, json);
            return json;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            this._logger.LogWarning(ex, "Guide {Path} failed.", path);
            return cached.Json;
        }
    }

    /// <summary>Asks whether there is an account.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it exists; <c>null</c> if the server couldn't be asked.</returns>
    public async Task<bool?> AccountExistsAsync(string loginName, CancellationToken cancellationToken)
    {
        try
        {
            using var request = this.CreateRequest(HttpMethod.Get, "api/accounts/" + Uri.EscapeDataString(loginName));
            using var response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound)
            {
                return response.IsSuccessStatusCode;
            }

            this._logger.LogError("Account lookup failed with {Status}.", (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            this._logger.LogError(ex, "Account lookup failed.");
        }

        return null;
    }

    /// <summary>Looks a character up by its name.</summary>
    /// <param name="name">The name, as the donor typed it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// <c>(true, character)</c> if it exists, <c>(true, null)</c> if it doesn't, and <c>(false, null)</c> if the server couldn't be asked.
    /// </returns>
    public async Task<(bool Answered, FoundCharacter? Character)> FindCharacterAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            using var request = this.CreateRequest(HttpMethod.Get, "api/characters/" + Uri.EscapeDataString(name));
            using var response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return (true, null);
            }

            if (!response.IsSuccessStatusCode)
            {
                this._logger.LogError("Character lookup failed with {Status}.", (int)response.StatusCode);
                return (false, null);
            }

            var node = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            // A server without the extension fields gives no free extension, so nobody pays for one which can't be given.
            var free = ((int?)node?["maximumInventoryExtensions"] - (int?)node?["inventoryExtensions"]) ?? 0;
            return (true, new((string?)node?["character"]?["name"] ?? name, Math.Max(free, 0)));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            this._logger.LogError(ex, "Character lookup failed.");
            return (false, null);
        }
    }

    /// <summary>Asks whether a character can get another name.</summary>
    /// <param name="newName">The wanted name.</param>
    /// <param name="currentName">The current name of the character.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// <c>Answered</c> is <c>false</c> if the server couldn't be asked; <c>Valid</c> tells whether the server allows the name,
    /// and <c>Available</c> whether no other character has it.
    /// </returns>
    public async Task<(bool Answered, bool Valid, bool Available)> CheckNewNameAsync(string newName, string currentName, CancellationToken cancellationToken)
    {
        try
        {
            using var request = this.CreateRequest(HttpMethod.Get, $"api/characters/{Uri.EscapeDataString(newName)}/availability?current={Uri.EscapeDataString(currentName)}");
            using var response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                this._logger.LogError("Check of a new character name failed with {Status}.", (int)response.StatusCode);
                return default;
            }

            var node = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            return (true, (bool?)node?["valid"] ?? false, (bool?)node?["available"] ?? false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            this._logger.LogError(ex, "Check of a new character name failed.");
            return default;
        }
    }

    /// <summary>
    /// Gives the reward of a donation: VIP and Legend days or the PvE buff to the account of the character, Magic Backpacks as inventory
    /// extensions of the character, another name or class for it, or the second page of the vault or the farm return to the account.
    /// </summary>
    /// <param name="order">The paid order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<RewardResult> GrantDonationRewardAsync(DonationOrder order, CancellationToken cancellationToken)
    {
        var (path, body) = order switch
        {
            { NewName: { } newName } => ("api/donations/rename", (object)new { loginName = order.LoginName, characterName = order.Character, newName, reference = order.Code }),
            { NewClass: { } newClass } => ("api/donations/class", new { loginName = order.LoginName, characterName = order.Character, classNumber = CharacterClasses.GetNumber(newClass), reference = order.Code }),
            { Backpacks: > 0 } => ("api/donations/inventory-extensions", new { characterName = order.Character, count = order.Backpacks, reference = order.Code }),
            { VaultExpansion: true } => ("api/donations/vault-expansion", new { loginName = order.LoginName, reference = order.Code }),
            { FarmReturn: true } => ("api/donations/farm-return", new { loginName = order.LoginName, reference = order.Code }),
            { LegendDays: > 0 } => ("api/donations/legend", new { characterName = order.Character, days = order.LegendDays, vipDays = order.VipDays, reference = order.Code }),
            { PveDays: > 0 } => ("api/donations/pve-buff", new { characterName = order.Character, days = order.PveDays, vipDays = order.VipDays, reference = order.Code }),
            _ => ("api/donations/vip", new { characterName = order.Character, days = order.VipDays, reference = order.Code }),
        };
        HttpResponseMessage response;
        try
        {
            using var request = this.CreateRequest(HttpMethod.Post, path);
            request.Content = new StringContent(
                JsonSerializer.Serialize(body),
                System.Text.Encoding.UTF8,
                "application/json");
            response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError)
        {
            // Nothing was sent, so nothing was given.
            return new(RewardStatus.Unavailable, "The game server is not reachable.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            this._logger.LogError(ex, "Reward of order {Code} didn't get an answer.", order.Code);
            return new(RewardStatus.Uncertain, "The game server didn't answer: " + ex.Message);
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            JsonNode? node = null;
            try
            {
                node = JsonNode.Parse(text);
            }
            catch (JsonException)
            {
            }

            // An unexpected failure answers with the HTML error page of the admin panel.
            var error = (string?)node?["error"] ?? (text.Length > 200 ? text[..200] + "…" : text);
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                    return new(RewardStatus.Granted, null, (string?)node?["loginName"], (DateTime?)node?["vipUntil"], (int?)node?["inventoryExtensions"], (DateTime?)node?["legendUntil"], (string?)node?["characterClass"], (DateTime?)node?["pveBuffUntil"]);
                case HttpStatusCode.Conflict when error.Contains("online", StringComparison.OrdinalIgnoreCase):
                    return new(RewardStatus.Online, "The account is online; the reward is given after the player logs out.");
                case HttpStatusCode.BadRequest:
                    return new(RewardStatus.Refused, error);
                case HttpStatusCode.Unauthorized:
                case HttpStatusCode.Forbidden:
                    this._logger.LogError("Reward refused with {Status}: the API key needs the CashShop role.", (int)response.StatusCode);
                    return new(RewardStatus.Unavailable, "The API key of the site needs the CashShop role.");
                case HttpStatusCode.NotFound:
                    return new(RewardStatus.Unavailable, "The game server has no donation API for this reward yet (update the server).");
                case HttpStatusCode.ServiceUnavailable:
                    return new(RewardStatus.Unavailable, error);
                default:
                    this._logger.LogError("Reward of order {Code} failed with {Status}: {Body}", order.Code, (int)response.StatusCode, text);
                    return new(RewardStatus.Uncertain, $"The game server answered {(int)response.StatusCode}: {error}");
            }
        }
    }

    private async Task<(OwnAccountResult Result, JsonNode? Node)> PostOwnAccountAsync(string loginName, string path, object body, CancellationToken cancellationToken)
    {
        try
        {
            using var request = this.CreateRequest(HttpMethod.Post, "api/accounts/" + Uri.EscapeDataString(loginName) + "/own" + path);
            request.Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
            using var response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                    return (OwnAccountResult.Ok, JsonNode.Parse(text));
                case HttpStatusCode.BadRequest:
                    return (OwnAccountResult.WrongPassword, null);
                case HttpStatusCode.Forbidden when text.Contains("administrator", StringComparison.Ordinal):
                    return (OwnAccountResult.NotAllowed, null);
                default:
                    this._logger.LogError("Account request {Path} failed with {Status}.", path, (int)response.StatusCode);
                    return (OwnAccountResult.Unavailable, null);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            this._logger.LogError(ex, "The game server API is not reachable.");
            return (OwnAccountResult.Unavailable, null);
        }
    }

    private async Task<(AccountMailResult Result, JsonNode? Node)> PostAccountMailAsync(string path, object body, CancellationToken cancellationToken)
    {
        try
        {
            using var request = this.CreateRequest(HttpMethod.Post, "api/accounts/" + path);
            request.Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
            using var response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                    return (AccountMailResult.Ok, JsonNode.Parse(text));
                case HttpStatusCode.BadRequest:
                    return (text.Contains("login name", StringComparison.Ordinal) ? AccountMailResult.PasswordIsLogin : AccountMailResult.Refused, null);
                case HttpStatusCode.Conflict:
                    return (AccountMailResult.Conflict, null);
                case HttpStatusCode.Forbidden when text.Contains("administrator", StringComparison.Ordinal):
                    return (AccountMailResult.NotAllowed, null);
                default:
                    this._logger.LogError("A request about a letter to a player failed with {Status}. Check the AccountMail settings of the game server.", (int)response.StatusCode);
                    return (AccountMailResult.Unavailable, null);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            this._logger.LogError(ex, "The game server API is not reachable.");
            return (AccountMailResult.Unavailable, null);
        }
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path)
    {
        var options = this._options.CurrentValue;
        var request = new HttpRequestMessage(method, new Uri(new Uri(options.ApiUrl.TrimEnd('/') + "/"), path));
        if (!string.IsNullOrWhiteSpace(options.ApiKey))
        {
            request.Headers.Add("X-Api-Key", options.ApiKey.Trim());
        }

        return request;
    }
}
