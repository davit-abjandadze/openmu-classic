using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Options;
using OldMu.Site;

var builder = WebApplication.CreateBuilder(args);
builder.Services.Configure<SiteOptions>(builder.Configuration.GetSection("Site"));
builder.Services.AddSingleton<ChallengeService>();
builder.Services.AddSingleton<BossBoard>();
builder.Services.AddSingleton<MarketBoard>();
builder.Services.AddSingleton<RegistrationLimiter>();
builder.Services.AddSingleton<DownloadThrottle>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<LoginGuard>();
builder.Services.AddHttpClient<GameServerApi>(client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.ConfigureHttpJsonOptions(json => json.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddHttpClient<CryptoBotClient>(client => client.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddHttpClient<NowPaymentsClient>(client => client.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddSingleton<DonationStore>();
builder.Services.AddSingleton<NewsStore>();
builder.Services.AddSingleton<TwitchStream>();
builder.Services.AddHttpClient(nameof(TwitchStream), client => client.Timeout = TimeSpan.FromSeconds(5))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<CrashReportStore>();
builder.Services.AddSingleton<DonationWorker>();
builder.Services.AddHttpClient(nameof(TelegramNotifier), client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<TelegramNotifier>();
builder.Services.AddHostedService(services => services.GetRequiredService<TelegramNotifier>());
builder.Services.AddSingleton<SupportFiles>();
builder.Services.AddSingleton<SupportStore>();
builder.Services.AddHttpClient(nameof(SupportFiles), client => client.Timeout = TimeSpan.FromMinutes(5));
builder.Services.AddHttpClient(nameof(SupportTelegramBot), client => client.Timeout = SupportTelegramBot.Timeout);
builder.Services.AddHostedService<SupportTelegramBot>();

// The request log of the http client names the address, and Telegram has the bot token in it.
builder.Logging.AddFilter("System.Net.Http.HttpClient." + nameof(TelegramNotifier), LogLevel.Warning);
builder.Logging.AddFilter("System.Net.Http.HttpClient." + nameof(SupportTelegramBot), LogLevel.Warning);
builder.Logging.AddFilter("System.Net.Http.HttpClient." + nameof(SupportFiles), LogLevel.Warning);
builder.Services.AddHostedService(services => services.GetRequiredService<DonationWorker>());

// The admin page of the donations signs in with a cookie, and so do the players on their account page, each with
// its own one. The keys are kept in the data folder, so a restart or a new container doesn't sign anybody out.
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(Path.GetFullPath(builder.Configuration["Site:DataDirectory"] ?? "data"), "keys")));
void ConfigureCookie(CookieAuthenticationOptions cookie, string name, TimeSpan duration)
{
    cookie.Cookie.Name = name;
    cookie.Cookie.HttpOnly = true;
    cookie.Cookie.SameSite = SameSiteMode.Strict;
    cookie.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    cookie.ExpireTimeSpan = duration;
    cookie.SlidingExpiration = true;

    // An API answers with a status, not with a redirect to a login page.
    cookie.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    cookie.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
}

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(cookie => ConfigureCookie(cookie, "oldmu_admin", TimeSpan.FromHours(12)))
    .AddCookie(PlayerEndpoints.Scheme, cookie => ConfigureCookie(cookie, "oldmu_player", TimeSpan.FromHours(2)));
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(limiter =>
{
    limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    limiter.OnRejected = (context, cancellationToken) =>
        new ValueTask(context.HttpContext.Response.WriteAsJsonAsync(new { error = "Too many requests. Wait a few minutes and try again." }, cancellationToken));

    // Against hammering the form itself; the number of created accounts is limited separately.
    limiter.AddPolicy("register", context => RateLimitPartition.GetFixedWindowLimiter(
        RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(10) }));
    limiter.AddPolicy("challenge", context => RateLimitPartition.GetFixedWindowLimiter(
        RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(10) }));
    limiter.AddPolicy("donate", context => RateLimitPartition.GetFixedWindowLimiter(
        RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(10) }));

    // The Android app sends a phone's crash reports at its next start: a handful at once, not a flood.
    limiter.AddPolicy("crash-report", context => RateLimitPartition.GetFixedWindowLimiter(
        RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(10) }));

    // Guessing the password of a player through the password change.
    limiter.AddPolicy("password", context => RateLimitPartition.GetFixedWindowLimiter(
        RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(15) }));

    // The account page: guessing a password from one address (LoginGuard counts per account), and reading the page.
    limiter.AddPolicy("player-login", context => RateLimitPartition.GetFixedWindowLimiter(
        RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 15, Window = TimeSpan.FromMinutes(15) }));
    limiter.AddPolicy("player", context => RateLimitPartition.GetFixedWindowLimiter(
        RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(5) }));

    // An open market page asks for the list twice a minute, and many players can share one address.
    limiter.AddPolicy(MarketEndpoints.RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 300, Window = TimeSpan.FromMinutes(5) }));

    // The support messenger: enough for a real talk, but no flood in the Telegram chat of the staff.
    limiter.AddPolicy(SupportEndpoints.WriteRateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(10) }));
    limiter.AddPolicy(SupportEndpoints.FileRateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(10) }));
    limiter.AddPolicy(SupportEndpoints.ReadRateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 300, Window = TimeSpan.FromMinutes(5) }));

    // The letters to players, and their links; the game server also limits the letters per address.
    limiter.AddPolicy("letters", context => RateLimitPartition.GetFixedWindowLimiter(
        RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(15) }));

    // Guessing the admin password: a few tries per address, and not many more from everybody together.
    limiter.AddPolicy("admin-login", context => RateLimitPartition.GetFixedWindowLimiter(
        RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(15) }));
});

var app = builder.Build();
var siteOptions = app.Services.GetRequiredService<IOptions<SiteOptions>>().Value;
if (siteOptions.TrustForwardedHeaders)
{
    var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto };

    // The proxy runs in the same docker network, whose address isn't known in advance.
    forwarded.KnownIPNetworks.Clear();
    forwarded.KnownProxies.Clear();

    // The proxy (Cloudflare) also accepts plain http; send those visitors to https. A request without
    // the header comes from the server itself (e.g. a local check) and is answered as it is. This runs
    // before UseForwardedHeaders, which takes the header away.
    app.Use(async (context, next) =>
    {
        var proto = context.Request.Headers["X-Forwarded-Proto"].ToString();
        if (string.Equals(proto, "http", StringComparison.OrdinalIgnoreCase))
        {
            var request = context.Request;
            context.Response.Redirect($"https://{request.Host}{request.PathBase}{request.Path}{request.QueryString}", permanent: true, preserveMethod: true);
            return;
        }

        if (string.Equals(proto, "https", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.Headers.StrictTransportSecurity = "max-age=31536000";
        }

        await next(context).ConfigureAwait(false);
    });

    app.UseForwardedHeaders(forwarded);
}

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "same-origin";
    headers["Content-Security-Policy"] = "default-src 'self'; img-src 'self' data: https://servera-mu.online https://mmotop.ru https://bestgames.to https://www.arena-top100.com https://www.top100arena.com https://nostalgic.gg https://muonline.net https://topservers200.com https://forum.ragezone.com https://muonline.io https://gamehot.net https://www.mutop100.com https://static-cdn.jtvnw.net; script-src 'self' https://player.twitch.tv; frame-src https://player.twitch.tv; style-src 'self' https://fonts.googleapis.com; font-src https://fonts.gstatic.com; worker-src 'self'; frame-ancestors 'none'";
    await next(context).ConfigureAwait(false);
});

app.UseRateLimiter();
// Only route site pages. Verification files and downloads keep their original URLs.
var pages = new Dictionary<string, string>(StringComparer.Ordinal);
foreach (var prefix in new[] { "/", "/ka/", "/ru/", "/es/" })
{
    foreach (var file in app.Environment.WebRootFileProvider.GetDirectoryContents(prefix))
    {
        if (!file.IsDirectory && file.Name.EndsWith(".html", StringComparison.Ordinal)
            && !file.Name.StartsWith("yandex_", StringComparison.Ordinal))
        {
            pages[prefix + Path.GetFileNameWithoutExtension(file.Name)] = prefix + file.Name;
        }
    }
}

app.Use(async (context, next) =>
{
    var request = context.Request;
    if ((HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        && request.Path.Value is { } path)
    {
        if (path.EndsWith(".html", StringComparison.Ordinal) && pages.ContainsKey(path[..^5]))
        {
            var target = path.EndsWith("/index.html", StringComparison.Ordinal) ? path[..^10] : path[..^5];
            context.Response.Redirect(request.PathBase + new PathString(target) + request.QueryString, permanent: true);
            return;
        }

        if (pages.TryGetValue(path, out var file))
        {
            request.Path = file;
        }
    }

    await next(context).ConfigureAwait(false);
});

// The game files go out at a limited speed, so that the game server keeps its part of the line.
var downloadThrottle = app.Services.GetRequiredService<DownloadThrottle>();
app.UseWhen(context => downloadThrottle.AppliesTo(context.Request.Path), downloads => downloads.Use(async (context, next) =>
{
    var body = context.Response.Body;
    context.Response.Body = new ThrottledStream(body, context.Response, downloadThrottle);
    try
    {
        await next(context).ConfigureAwait(false);
    }
    finally
    {
        context.Response.Body = body;
    }
}));

app.UseDefaultFiles();
// The Android app below /updates/ (publish-android-update.py): not a type ASP.NET serves by itself.
var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".apk"] = "application/vnd.android.package-archive";
app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = contentTypes,
    // Browsers may keep pictures for a week and styles and scripts for a day (page speed counts for
    // search engines). The pages themselves are checked every time.
    OnPrepareResponse = context =>
    {
        var path = context.Context.Request.Path;
        if (path.StartsWithSegments("/img") || path.StartsWithSegments("/hall") || path.Equals("/favicon.ico"))
        {
            context.Context.Response.Headers.CacheControl = "public, max-age=604800";
        }
        else if (path.StartsWithSegments("/css") || path.StartsWithSegments("/js"))
        {
            context.Context.Response.Headers.CacheControl = "public, max-age=86400";
        }
        else if (path.Equals("/updates/OldMu.apk", StringComparison.OrdinalIgnoreCase))
        {
            // The manual download of the Android app keeps its name from release to release: always the latest.
            context.Context.Response.Headers.CacheControl = "no-cache";
        }
    },
});
app.UseAuthentication();
app.UseAuthorization();
app.MapDonationEndpoints();
app.MapNewsEndpoints();
app.MapCrashReportEndpoints();
app.MapPlayerEndpoints();
app.MapCoinEndpoints();
app.MapMarketEndpoints();
app.MapSupportEndpoints();

app.MapGet("/api/bosses", async (BossBoard board, HttpResponse response, CancellationToken token) =>
{
    response.Headers.CacheControl = "no-store";
    var channels = await board.ReadAsync(token);
    return Results.Ok(new { now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), channels });
});

app.MapGet("/api/status", async (GameServerApi api, IOptionsMonitor<SiteOptions> options, CancellationToken cancellationToken) =>
{
    var status = await api.GetStatusAsync(cancellationToken).ConfigureAwait(false);
    return Results.Ok(new { online = status.Online, players = status.Players, downloadUrl = options.CurrentValue.DownloadUrl, discordUrl = options.CurrentValue.DiscordUrl });
});

static async Task<JsonArray?> ReadOlympiadBoardAsync(string path, CancellationToken cancellationToken)
{
    try
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var publication = await JsonNode.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (publication?["expires"]?.GetValue<DateTimeOffset>() is not { } expires)
        {
            return null;
        }

        return expires > DateTimeOffset.UtcNow ? publication["rows"] as JsonArray : [];
    }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or FormatException or InvalidOperationException)
    {
        return null;
    }
}

// The boards of the ranking page and the server API path of each.
var rankingBoards = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
{
    ["characters"] = "characters?limit=100",
    ["online"] = GameServerApi.OnlineRankingPath,
    ["heroes"] = "heroes",
    ["olympiad"] = "olympiad",
    ["pvp-week"] = "pvp?allTime=false&limit=50",
    ["pvp-all"] = "pvp?allTime=true&limit=50",
    ["devil-square"] = "minigames/DevilSquare",
    ["blood-castle"] = "minigames/BloodCastle",
    ["guilds"] = GameServerApi.GuildRankingPath,
};

app.MapGet("/api/rankings/{board}", async (string board, GameServerApi api, CancellationToken cancellationToken) =>
{
    if (!rankingBoards.TryGetValue(board, out var path))
    {
        return Results.NotFound(new { error = "Unknown ranking." });
    }

    var status = await api.GetStatusAsync(cancellationToken).ConfigureAwait(false);
    var entries = path switch
    {
        "heroes" => await ReadOlympiadBoardAsync(builder.Configuration["Site:OlympiadHeroesFile"] ?? "Olympiad/public/heroes-0.json", cancellationToken).ConfigureAwait(false),
        "olympiad" => await ReadOlympiadBoardAsync(builder.Configuration["Site:OlympiadRankingFile"] ?? "Olympiad/public/olympiad-0.json", cancellationToken).ConfigureAwait(false),
        _ => await api.GetRankingAsync(path, cancellationToken).ConfigureAwait(false),
    };
    if (entries is null)
    {
        return Results.Json(new { error = "The ranking is not available right now." }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    // The running week of the Olympiad is anonymous: only who takes part is told. The results come with the Heroes
    // of the next week. The order of the server is the standing, so it must not be passed on, either.
    if (path == "olympiad")
    {
        var participants = entries.OfType<JsonObject>()
            .Select(entry => new
            {
                name = (string?)entry["name"] ?? string.Empty,
                characterClass = (string?)entry["characterClass"] ?? string.Empty,
            })
            .OrderBy(entry => entry.name, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new { entry.name, entry.characterClass, online = status.Names.Contains(entry.name) })
            .ToList();
        return Results.Ok(new { board, players = status.Players, serverOnline = status.Online, entries = participants });
    }

    if (path == GameServerApi.GuildRankingPath)
    {
        var guilds = entries.OfType<JsonObject>().Select(entry => new
        {
            rank = (int?)entry["rank"] ?? 0,
            name = (string?)entry["name"] ?? string.Empty,
            master = (string?)entry["master"],
            members = (int?)entry["members"] ?? 0,
            score = (int?)entry["score"] ?? 0,
            alliance = (string?)entry["alliance"],
            logo = (string?)entry["logo"],
            online = (string?)entry["master"] is { } master && status.Names.Contains(master),
        }).ToList();
        return Results.Ok(new { board, players = status.Players, serverOnline = status.Online, entries = guilds });
    }

    // The server's fields are copied into new objects: the cached nodes must not get another parent,
    // and only the fields which the page shows are passed on.
    var rows = entries.OfType<JsonObject>().Select(entry =>
    {
        var name = (string?)(entry["name"] ?? entry["characterName"]) ?? string.Empty;
        return new
        {
            rank = (int?)entry["rank"] ?? 0,
            name,
            characterClass = (string?)(entry["characterClass"] ?? entry["className"]) ?? string.Empty,
            guild = path == "heroes" ? (string?)entry["guild"] : null,
            equipment = path == "heroes" && entry["equipment"] is JsonArray gear
                ? gear.OfType<JsonObject>().Take(8).Select(item => new
                {
                    slot = (int?)item["slot"],
                    group = (int?)item["group"],
                    number = (int?)item["number"],
                    level = (int?)item["level"],
                }).ToArray()
                : null,
            level = (int?)entry["level"],
            resets = (int?)entry["resets"],
            wins = (int?)entry["wins"],
            losses = (int?)entry["losses"],
            prestige = (int?)entry["prestige"],
            kills = (int?)entry["kills"],
            deaths = (int?)entry["deaths"],
            assists = (int?)entry["assists"],
            score = (long?)entry["totalScore"],
            games = (int?)entry["gameCount"],
            online = path == GameServerApi.OnlineRankingPath || status.Names.Contains(name),
            legend = (bool?)entry["legend"] ?? false,
        };
    }).ToList();
    return Results.Ok(new { board, players = status.Players, serverOnline = status.Online, entries = rows });
});

app.MapGet("/api/guide/exchange", async (GameServerApi api, CancellationToken cancellationToken) =>
    await api.GetGuideAsync("exchange", cancellationToken).ConfigureAwait(false) is { } json
        ? Results.Text(json, "application/json")
        : Results.Json(new { error = "The exchange list is not available right now." }, statusCode: StatusCodes.Status503ServiceUnavailable));

app.MapGet("/api/register/challenge", (ChallengeService challenges) =>
{
    var (token, bits) = challenges.Issue();
    return Results.Ok(new { token, bits });
}).RequireRateLimiting("challenge");

app.MapPost("/api/register", async (RegisterRequest request, HttpContext context, ChallengeService challenges, RegistrationLimiter limiter, GameServerApi api, ILogger<Program> logger) =>
{
    var ip = RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress);

    // The "website" field is hidden from people; only form-filling bots put something in.
    if (!string.IsNullOrEmpty(request.Website))
    {
        logger.LogInformation("Registration from {Ip} dropped by the honeypot.", ip);
        return Results.BadRequest(new { error = "The security check failed. Try again." });
    }

    var login = request.Login?.Trim() ?? string.Empty;
    var email = request.Email?.Trim() ?? string.Empty;
    var password = request.Password ?? string.Empty;
    if (!Validation.LoginName().IsMatch(login))
    {
        return Results.BadRequest(new { error = "The login must have 4 to 10 letters (a-z) or digits.", field = "login" });
    }

    if (!Validation.Password().IsMatch(password))
    {
        return Results.BadRequest(new { error = "The password must have 6 to 20 characters, without spaces.", field = "password" });
    }

    if (!Validation.IsEmail(email))
    {
        return Results.BadRequest(new { error = "Enter a valid e-mail address.", field = "email" });
    }

    if (password != request.PasswordRepeat)
    {
        return Results.BadRequest(new { error = "The passwords don't match.", field = "repeat" });
    }

    if (string.Equals(login, password, StringComparison.OrdinalIgnoreCase))
    {
        return Results.BadRequest(new { error = "The password must not be the same as the login.", field = "password" });
    }

    if (!request.AcceptTerms)
    {
        return Results.BadRequest(new { error = "Accept the terms to create an account.", field = "terms" });
    }

    if (challenges.Verify(request.Token, request.Nonce) is { } challengeError)
    {
        return Results.BadRequest(new { error = challengeError });
    }

    if (limiter.TryReserve(ip, out var reservation) is { } limitError)
    {
        return Results.Json(new { error = limitError }, statusCode: StatusCodes.Status429TooManyRequests);
    }

    var result = await api.CreateAccountAsync(login, password, email, context.RequestAborted).ConfigureAwait(false);
    if (result != CreateAccountResult.Created)
    {
        limiter.Release(reservation);
    }

    switch (result)
    {
        case CreateAccountResult.Created:
            logger.LogInformation("Account {Login} created from {Ip}.", login, ip);
            var (letter, _) = await api.SendEmailConfirmationAsync(login, password, email, request.Language, context.RequestAborted).ConfigureAwait(false);
            return Results.Ok(new { login, letterSent = letter == AccountMailResult.Ok });
        case CreateAccountResult.Taken:
            return Results.Conflict(new { error = "This login is already taken.", field = "login" });
        case CreateAccountResult.Invalid:
            return Results.BadRequest(new { error = "The server refused this login, e-mail or password.", field = "login" });
        default:
            return Results.Json(new { error = "Registration is not available right now. Please try again later." }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}).RequireRateLimiting("register");

app.MapPost("/api/account/password", async (ChangePasswordRequest request, HttpContext context, GameServerApi api, LoginGuard guard, ILogger<Program> logger) =>
{
    var login = request.Login?.Trim() ?? string.Empty;
    var current = request.CurrentPassword ?? string.Empty;
    var password = request.NewPassword ?? string.Empty;
    if (!Validation.LoginName().IsMatch(login))
    {
        return Results.BadRequest(new { error = "The login must have 4 to 10 letters (a-z) or digits.", field = "login" });
    }

    if (current.Length == 0)
    {
        return Results.BadRequest(new { error = "Enter your current password.", field = "current" });
    }

    if (!Validation.Password().IsMatch(password))
    {
        return Results.BadRequest(new { error = "The password must have 6 to 20 characters, without spaces.", field = "password" });
    }

    if (password != request.NewPasswordRepeat)
    {
        return Results.BadRequest(new { error = "The passwords don't match.", field = "repeat" });
    }

    if (string.Equals(login, password, StringComparison.OrdinalIgnoreCase))
    {
        return Results.BadRequest(new { error = "The password must not be the same as the login.", field = "password" });
    }

    if (password == current)
    {
        return Results.BadRequest(new { error = "The new password must be different from the current one.", field = "password" });
    }

    if (!guard.TryBegin(login, out var attempt))
    {
        return PlayerEndpoints.TooManyAttempts();
    }

    var ip = RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress);
    var result = await api.ChangePasswordAsync(login, current, password, context.RequestAborted).ConfigureAwait(false);
    if (result != ChangePasswordResult.WrongPassword)
    {
        guard.Forgive(attempt);
    }

    switch (result)
    {
        case ChangePasswordResult.Changed:
            logger.LogInformation("Password of account {Login} changed from {Ip}.", login, ip);
            return Results.Ok(new { login });
        case ChangePasswordResult.WrongPassword:
            logger.LogInformation("Password change of account {Login} from {Ip} failed: wrong login or password.", login, ip);
            return Results.BadRequest(new { error = "The login or the current password is wrong.", field = "current" });
        case ChangePasswordResult.Online:
            return Results.Conflict(new { error = "The account is in the game. Log out first, then try again." });
        case ChangePasswordResult.NotAllowed:
            return Results.Json(new { error = "The password of this account can't be changed here." }, statusCode: StatusCodes.Status403Forbidden);
        default:
            return Results.Json(new { error = "The password change is not available right now. Please try again later." }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}).RequireRateLimiting("password");

app.Run();

/// <summary>The registration form.</summary>
/// <param name="Login">The login name.</param>
/// <param name="Email">The e-mail address; nothing is sent to it, so it isn't known whether it exists.</param>
/// <param name="Password">The password.</param>
/// <param name="PasswordRepeat">The repeated password.</param>
/// <param name="Website">The honeypot field, which must stay empty.</param>
/// <param name="Token">The proof-of-work challenge.</param>
/// <param name="Nonce">The solution of the challenge.</param>
/// <param name="AcceptTerms">A value indicating whether the terms and the privacy policy have been accepted.</param>
/// <param name="Language">The language of the page, for the letter.</param>
internal sealed record RegisterRequest(string? Login, string? Email, string? Password, string? PasswordRepeat, string? Website, string? Token, string? Nonce, bool AcceptTerms, string? Language);

/// <summary>The form of the password change.</summary>
/// <param name="Login">The login name.</param>
/// <param name="CurrentPassword">The current password.</param>
/// <param name="NewPassword">The new password.</param>
/// <param name="NewPasswordRepeat">The repeated new password.</param>
internal sealed record ChangePasswordRequest(string? Login, string? CurrentPassword, string? NewPassword, string? NewPasswordRepeat);

/// <summary>The rules for login names, passwords and e-mail addresses.</summary>
/// <remarks>
/// The client takes at most 10 characters for the login and 20 for the password. Logins are kept
/// to letters and digits, which are easy to type and can't be confused.
/// </remarks>
internal static partial class Validation
{
    [GeneratedRegex("^[A-Za-z0-9]{4,10}$")]
    public static partial Regex LoginName();

    [GeneratedRegex("^[\\x21-\\x7E]{6,20}$")]
    public static partial Regex Password();

    [GeneratedRegex(@"^[\x21-\x3F\x41-\x7E]{1,64}@(?:[A-Za-z0-9-]+\.)+[A-Za-z0-9-]{2,}\z")]
    private static partial Regex Email();

    /// <summary>Gets whether a text is an address which the game server accepts, too.</summary>
    /// <param name="text">The text.</param>
    /// <returns><c>true</c>, if it's one.</returns>
    public static bool IsEmail(string text) => text.Length <= 100 && Email().IsMatch(text);
}
