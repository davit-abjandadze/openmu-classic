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

/// <summary>The result of a VIP grant.</summary>
public enum VipGrantStatus
{
    /// <summary>The VIP status was given.</summary>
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

/// <summary>The result of a VIP grant.</summary>
/// <param name="Status">The status.</param>
/// <param name="Error">The problem, if any.</param>
/// <param name="LoginName">The account which got the VIP status.</param>
/// <param name="VipUntil">The new end of the VIP status (UTC).</param>
public sealed record VipGrantResult(VipGrantStatus Status, string? Error, string? LoginName = null, DateTime? VipUntil = null);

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
/// Talks to the admin panel API of the game server: <c>POST api/accounts</c>, <c>GET api/status</c> and <c>GET api/rankings</c>.
/// </summary>
public sealed class GameServerApi
{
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
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<CreateAccountResult> CreateAccountAsync(string loginName, string password, CancellationToken cancellationToken)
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
            request.Content = new StringContent(JsonSerializer.Serialize(new { loginName, password }), System.Text.Encoding.UTF8, "application/json");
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
        if (RankingCache.TryGetValue(path, out var cached) && DateTime.UtcNow - cached.Time < RankingCacheDuration)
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

    /// <summary>Looks a character up by its name.</summary>
    /// <param name="name">The name, as the donor typed it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// <c>(true, exact name)</c> if it exists, <c>(true, null)</c> if it doesn't, and <c>(false, null)</c> if the server couldn't be asked.
    /// </returns>
    public async Task<(bool Answered, string? Name)> FindCharacterAsync(string name, CancellationToken cancellationToken)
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
            return (true, (string?)node?["character"]?["name"] ?? name);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            this._logger.LogError(ex, "Character lookup failed.");
            return (false, null);
        }
    }

    /// <summary>Gives the account of a character the VIP days of a donation.</summary>
    /// <param name="order">The paid order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<VipGrantResult> GrantDonationVipAsync(DonationOrder order, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            using var request = this.CreateRequest(HttpMethod.Post, "api/donations/vip");
            request.Content = new StringContent(
                JsonSerializer.Serialize(new { characterName = order.Character, days = order.VipDays, reference = order.Code }),
                System.Text.Encoding.UTF8,
                "application/json");
            response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError)
        {
            // Nothing was sent, so nothing was given.
            return new(VipGrantStatus.Unavailable, "The game server is not reachable.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            this._logger.LogError(ex, "VIP grant of order {Code} didn't get an answer.", order.Code);
            return new(VipGrantStatus.Uncertain, "The game server didn't answer: " + ex.Message);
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
                    return new(VipGrantStatus.Granted, null, (string?)node?["loginName"], (DateTime?)node?["vipUntil"]);
                case HttpStatusCode.Conflict when error.Contains("online", StringComparison.OrdinalIgnoreCase):
                    return new(VipGrantStatus.Online, "The account is online; the VIP is given after the player logs out.");
                case HttpStatusCode.BadRequest:
                    return new(VipGrantStatus.Refused, error);
                case HttpStatusCode.Unauthorized:
                case HttpStatusCode.Forbidden:
                    this._logger.LogError("VIP grant refused with {Status}: the API key needs the CashShop role.", (int)response.StatusCode);
                    return new(VipGrantStatus.Unavailable, "The API key of the site needs the CashShop role.");
                case HttpStatusCode.NotFound:
                    return new(VipGrantStatus.Unavailable, "The game server has no donation API yet (update the server).");
                case HttpStatusCode.ServiceUnavailable:
                    return new(VipGrantStatus.Unavailable, error);
                default:
                    this._logger.LogError("VIP grant of order {Code} failed with {Status}: {Body}", order.Code, (int)response.StatusCode, text);
                    return new(VipGrantStatus.Uncertain, $"The game server answered {(int)response.StatusCode}: {error}");
            }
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
