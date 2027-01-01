namespace OldMu.Site;

using System.Security.Claims;
using System.Text.Json.Nodes;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;

/// <summary>
/// The account page (<c>/account</c>): players sign in with the login and password of the game and see their
/// characters, statuses, Mu Coins and orders. They can log their account out of the game, move a character to the
/// town and spend Mu Coins (<see cref="CoinEndpoints"/>); else it changes nothing of the game, only the messages about their characters, the e-mail address and, with the link of a letter to it, a forgotten
/// password (<c>/recover</c>).
/// </summary>
/// <remarks>
/// The site never keeps the password. The game server answers the right one with a stamp, which is kept in the
/// encrypted cookie and is worthless after a password change.
/// </remarks>
public static class PlayerEndpoints
{
    /// <summary>The authentication scheme of the players; the admin page has its own one, so neither opens the other.</summary>
    public const string Scheme = "Player";

    /// <summary>The claim with the stamp of <see cref="GameServerApi.SignInAsync"/>, for the requests about the own account.</summary>
    internal const string StampClaim = "stamp";

    private const int MaximumOrders = 30;

    /// <summary>One logout of the game per account and minute, so that an open page can't keep a player out of it.</summary>
    private static readonly PartitionedRateLimiter<string> GameLogoutLimiter = PartitionedRateLimiter.Create<string, string>(
        login => RateLimitPartition.GetFixedWindowLimiter(login, _ => new FixedWindowRateLimiterOptions { PermitLimit = 1, Window = TimeSpan.FromMinutes(1) }));

    /// <summary>Three moves to the town per account and minute, because it's a help for stuck characters and not a way to travel.</summary>
    private static readonly PartitionedRateLimiter<string> TownLimiter = PartitionedRateLimiter.Create<string, string>(
        login => RateLimitPartition.GetFixedWindowLimiter(login, _ => new FixedWindowRateLimiterOptions { PermitLimit = 3, Window = TimeSpan.FromMinutes(1) }));

    /// <summary>Maps the endpoints of the account page.</summary>
    /// <param name="app">The app.</param>
    public static void MapPlayerEndpoints(this WebApplication app)
    {
        app.MapPost("/api/account/login", async (PlayerLoginRequest request, HttpContext context, GameServerApi api, LoginGuard guard, ILogger<LoginGuard> logger) =>
        {
            var login = request.Login?.Trim() ?? string.Empty;
            if (!Validation.LoginName().IsMatch(login))
            {
                return Results.BadRequest(new { error = "The login must have 4 to 10 letters (a-z) or digits.", field = "login" });
            }

            if (string.IsNullOrEmpty(request.Password))
            {
                return Results.BadRequest(new { error = "Enter your password.", field = "password" });
            }

            if (!guard.TryBegin(login, out var attempt))
            {
                return TooManyAttempts();
            }

            var ip = RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress);
            var (result, name, stamp) = await api.SignInAsync(login, request.Password, context.RequestAborted).ConfigureAwait(false);
            if (result != OwnAccountResult.WrongPassword)
            {
                guard.Forgive(attempt);
            }

            switch (result)
            {
                case OwnAccountResult.Ok:
                    var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, name!), new Claim(StampClaim, stamp!)], Scheme);

                    // Not persistent: it ends with the browser, because many play on shared computers.
                    await context.SignInAsync(Scheme, new ClaimsPrincipal(identity)).ConfigureAwait(false);
                    logger.LogInformation("Account {Login} signed in on the site from {Ip}.", name, ip);
                    return Results.Ok(new { login = name });
                case OwnAccountResult.WrongPassword:
                    logger.LogInformation("Sign-in of account {Login} from {Ip} failed: wrong login or password.", login, ip);
                    return Results.BadRequest(new { error = "The login or the password is wrong.", field = "password" });
                default:
                    return Problem(result);
            }
        }).RequireRateLimiting("player-login");

        var player = app.MapGroup("/api/account").RequireAuthorization(policy => policy.AddAuthenticationSchemes(Scheme).RequireAuthenticatedUser());
        player.MapPost("/logout", async (HttpContext context) =>
        {
            await context.SignOutAsync(Scheme).ConfigureAwait(false);
            return Results.Ok();
        });

        player.MapGet("/me", async (HttpContext context, GameServerApi api, DonationStore donations) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var login = context.User.Identity?.Name ?? string.Empty;
            var (result, account) = await api.GetOwnAccountAsync(login, context.User.FindFirstValue(StampClaim) ?? string.Empty, context.RequestAborted).ConfigureAwait(false);
            if (result == OwnAccountResult.WrongPassword)
            {
                // The password was changed after the sign-in.
                await context.SignOutAsync(Scheme).ConfigureAwait(false);
                return Results.Json(new { error = "Your session is over. Sign in again." }, statusCode: StatusCodes.Status401Unauthorized);
            }

            if (result != OwnAccountResult.Ok || account is null)
            {
                return Problem(result);
            }

            var characters = (account["characters"] as JsonArray ?? [])
                .Where(c => c?["name"] is not null)
                .ToDictionary(c => (string)c!["name"]!, c => (DateTime?)c!["createdUtc"] ?? DateTime.MinValue, StringComparer.Ordinal);
            return Results.Ok(new
            {
                account,
                coins = donations.GetCoinBalance(login),
                services = CoinEndpoints.GetServices(donations.GetSettings()),
                orders = donations.Find(order => IsOwn(order, login, characters)).Take(MaximumOrders).Select(ToView),
            });
        }).RequireRateLimiting("player");

        player.MapPost("/game-logout", async (HttpContext context, GameServerApi api, ILogger<LoginGuard> logger) =>
        {
            var login = context.User.Identity?.Name ?? string.Empty;
            using var permit = GameLogoutLimiter.AttemptAcquire(login);
            if (!permit.IsAcquired)
            {
                return Results.Json(new { error = "Wait a minute and try again." }, statusCode: StatusCodes.Status429TooManyRequests);
            }

            var (result, isLoggedOut) = await api.LogOutOfGameAsync(login, context.User.FindFirstValue(StampClaim) ?? string.Empty, context.RequestAborted).ConfigureAwait(false);
            logger.LogInformation("Account {Login} logged out of the game from {Ip}: {Result}, was in the game: {LoggedOut}.", login, RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress), result, isLoggedOut);
            switch (result)
            {
                case OwnAccountResult.Ok:
                    return Results.Ok(new { loggedOut = isLoggedOut });
                case OwnAccountResult.WrongPassword:
                    // The password was changed after the sign-in.
                    await context.SignOutAsync(Scheme).ConfigureAwait(false);
                    return Results.Json(new { error = "Your session is over. Sign in again." }, statusCode: StatusCodes.Status401Unauthorized);
                default:
                    return Problem(result);
            }
        }).RequireRateLimiting("player");

        player.MapPost("/character-to-town", async (PlayerCharacterRequest request, HttpContext context, GameServerApi api, ILogger<LoginGuard> logger) =>
        {
            if (request.Character is not { Length: > 0 and <= 10 } character)
            {
                return Results.BadRequest(new { error = "Something went wrong. Please try again." });
            }

            var login = context.User.Identity?.Name ?? string.Empty;
            using var permit = TownLimiter.AttemptAcquire(login);
            if (!permit.IsAcquired)
            {
                return Results.Json(new { error = "Wait a minute and try again." }, statusCode: StatusCodes.Status429TooManyRequests);
            }

            var (result, status) = await api.MoveCharacterToTownAsync(login, context.User.FindFirstValue(StampClaim) ?? string.Empty, character, context.RequestAborted).ConfigureAwait(false);
            logger.LogInformation("Character {Character} of account {Login} moved to the town from {Ip}: {Result}, {Status}.", character, login, RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress), result, status);
            switch (result)
            {
                case OwnAccountResult.Ok:
                    return Results.Ok(new { status });
                case OwnAccountResult.WrongPassword:
                    // The password was changed after the sign-in.
                    await context.SignOutAsync(Scheme).ConfigureAwait(false);
                    return Results.Json(new { error = "Your session is over. Sign in again." }, statusCode: StatusCodes.Status401Unauthorized);
                default:
                    return Problem(result);
            }
        }).RequireRateLimiting("player");

        player.MapPost("/discord-code", async (PlayerPasswordRequest request, HttpContext context, GameServerApi api, LoginGuard guard, ILogger<LoginGuard> logger) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var login = context.User.Identity?.Name ?? string.Empty;
            if (string.IsNullOrEmpty(request.Password))
            {
                return Results.BadRequest(new { error = "Enter your password.", field = "password" });
            }

            if (!guard.TryBegin(login, out var attempt))
            {
                return TooManyAttempts();
            }

            var (result, code, minutes) = await api.CreateDiscordCodeAsync(login, request.Password, context.RequestAborted).ConfigureAwait(false);
            if (result != OwnAccountResult.WrongPassword)
            {
                guard.Forgive(attempt);
            }

            var ip = RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress);
            logger.LogInformation("Discord code for account {Login} from {Ip}: {Result}.", login, ip, result);
            return result switch
            {
                OwnAccountResult.Ok => Results.Ok(new { code, minutes }),
                OwnAccountResult.WrongPassword => Results.BadRequest(new { error = "The password is wrong.", field = "password" }),
                _ => Problem(result),
            };
        }).RequireRateLimiting("player-login");

        player.MapPost("/telegram-link", async (PlayerTelegramRequest request, HttpContext context, GameServerApi api) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var (result, link) = await api.CreateTelegramLinkAsync(context.User.Identity?.Name ?? string.Empty, context.User.FindFirstValue(StampClaim) ?? string.Empty, request.Language, context.RequestAborted).ConfigureAwait(false);
            return result == OwnAccountResult.Ok
                ? Results.Ok(new { url = (string?)link?["url"], bot = (string?)link?["botName"], message = (string?)link?["message"], minutes = (int?)link?["validMinutes"] })
                : await SessionOverOrProblemAsync(context, result).ConfigureAwait(false);
        }).RequireRateLimiting("player");

        player.MapPost("/telegram-unlink", async (HttpContext context, GameServerApi api) =>
        {
            var result = await api.UnlinkTelegramAsync(context.User.Identity?.Name ?? string.Empty, context.User.FindFirstValue(StampClaim) ?? string.Empty, context.RequestAborted).ConfigureAwait(false);
            return result == OwnAccountResult.Ok ? Results.Ok(new { }) : await SessionOverOrProblemAsync(context, result).ConfigureAwait(false);
        }).RequireRateLimiting("player");

        player.MapPost("/notifications", async (PlayerNotificationRequest request, HttpContext context, GameServerApi api) =>
        {
            if (request is not ({ Service: "discord" or "telegram", Type: "death" or "restart" } or { Service: "telegram", Type: "level" }))
            {
                return Results.BadRequest(new { error = "Something went wrong. Please try again." });
            }

            var result = await api.SetNotificationAsync(context.User.Identity?.Name ?? string.Empty, context.User.FindFirstValue(StampClaim) ?? string.Empty, request.Service, request.Type, request.Enabled, context.RequestAborted).ConfigureAwait(false);
            return result == OwnAccountResult.Ok ? Results.Ok(new { }) : await SessionOverOrProblemAsync(context, result).ConfigureAwait(false);
        }).RequireRateLimiting("player");

        player.MapPost("/email", async (PlayerEmailRequest request, HttpContext context, GameServerApi api, LoginGuard guard, ILogger<LoginGuard> logger) =>
        {
            var login = context.User.Identity?.Name ?? string.Empty;
            var email = request.Email?.Trim() ?? string.Empty;
            if (!Validation.IsEmail(email))
            {
                return Results.BadRequest(new { error = "Enter a valid e-mail address.", field = "email" });
            }

            if (string.IsNullOrEmpty(request.Password))
            {
                return Results.BadRequest(new { error = "Enter your password.", field = "password" });
            }

            if (!guard.TryBegin(login, out var attempt))
            {
                return TooManyAttempts();
            }

            var (result, isConfirmed) = await api.SendEmailConfirmationAsync(login, request.Password, email, request.Language, context.RequestAborted).ConfigureAwait(false);
            if (result != AccountMailResult.Refused)
            {
                guard.Forgive(attempt);
            }

            var ip = RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress);
            logger.LogInformation("Letter to confirm the address of account {Login} from {Ip}: {Result}.", login, ip, result);
            return result switch
            {
                AccountMailResult.Ok => Results.Ok(new { email, confirmed = isConfirmed }),
                AccountMailResult.Refused => Results.BadRequest(new { error = "The password is wrong.", field = "password" }),
                AccountMailResult.Conflict => Results.Conflict(new { error = "A letter was sent just now. Wait a few minutes and try again." }),
                _ => LetterProblem(result),
            };
        }).RequireRateLimiting("player-login");

        MapLetterEndpoints(app);
    }

    /// <summary>Maps the endpoints of the page <c>/recover</c>, to which the links in the letters lead. They need no session.</summary>
    private static void MapLetterEndpoints(WebApplication app)
    {
        app.MapPost("/api/account/email/confirm", async (LetterLinkRequest request, HttpContext context, GameServerApi api, ILogger<LoginGuard> logger) =>
        {
            var (result, login) = await api.ConfirmEmailAsync(request.Token ?? string.Empty, context.RequestAborted).ConfigureAwait(false);
            if (result != AccountMailResult.Ok)
            {
                return LetterProblem(result);
            }

            logger.LogInformation("Address of account {Login} confirmed from {Ip}.", login, RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress));
            return Results.Ok(new { login });
        }).RequireRateLimiting("letters");

        app.MapPost("/api/account/recovery", async (RecoveryRequest request, HttpContext context, GameServerApi api, ILogger<LoginGuard> logger) =>
        {
            var account = request.Account?.Trim() ?? string.Empty;
            if (!Validation.LoginName().IsMatch(account) && !Validation.IsEmail(account))
            {
                return Results.BadRequest(new { error = "Enter your login or your e-mail address.", field = "account" });
            }

            var result = await api.RequestRecoveryAsync(account, request.Language, context.RequestAborted).ConfigureAwait(false);
            logger.LogInformation("Letter for a new password requested from {Ip}: {Result}.", RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress), result);
            return result == AccountMailResult.Ok ? Results.Ok(new { }) : LetterProblem(result);
        }).RequireRateLimiting("letters");

        app.MapPost("/api/account/recovery/password", async (RecoverPasswordRequest request, HttpContext context, GameServerApi api, ILogger<LoginGuard> logger) =>
        {
            var password = request.Password ?? string.Empty;
            if (!Validation.Password().IsMatch(password))
            {
                return Results.BadRequest(new { error = "The password must have 6 to 20 characters, without spaces.", field = "password" });
            }

            if (password != request.PasswordRepeat)
            {
                return Results.BadRequest(new { error = "The passwords don't match.", field = "repeat" });
            }

            var (result, login) = await api.RecoverPasswordAsync(request.Token ?? string.Empty, password, context.RequestAborted).ConfigureAwait(false);
            switch (result)
            {
                case AccountMailResult.Ok:
                    logger.LogInformation("Forgotten password of account {Login} replaced from {Ip}.", login, RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress));
                    return Results.Ok(new { login });
                case AccountMailResult.PasswordIsLogin:
                    return Results.BadRequest(new { error = "The password must not be the same as the login.", field = "password" });
                case AccountMailResult.Conflict:
                    return Results.Conflict(new { error = "The account is in the game. Log out first, then try again." });
                default:
                    return LetterProblem(result);
            }
        }).RequireRateLimiting("letters");
    }

    /// <summary>The answer when too many wrong passwords were tried for one account.</summary>
    /// <returns>The answer.</returns>
    public static IResult TooManyAttempts()
        => Results.Json(new { error = "Too many wrong passwords for this account. Try again in 15 minutes." }, statusCode: StatusCodes.Status429TooManyRequests);

    /// <summary>
    /// Whether an order belongs to the account. The game server names the account when it gives the reward; before
    /// that, there is only the character. An order which is older than the character was made for a deleted
    /// one of the same name.
    /// </summary>
    private static bool IsOwn(DonationOrder order, string login, Dictionary<string, DateTime> characters)
        => string.IsNullOrEmpty(order.LoginName)
            ? characters.TryGetValue(order.Character, out var created) && order.CreatedUtc >= created
            : string.Equals(order.LoginName, login, StringComparison.Ordinal);

    private static object ToView(DonationOrder order) => new
    {
        order.Id,
        order.Code,
        order.Character,
        order.Coins,
        order.VipDays,
        order.LegendDays,
        order.PveDays,
        order.Backpacks,
        order.VaultExpansion,
        order.FarmReturn,
        order.NewName,
        order.NewClass,
        method = DonationEndpoints.ToName(order.Method),
        order.Amount,
        order.Currency,
        status = order.Status.ToString().ToLowerInvariant(),
        order.CreatedUtc,
    };

    private static IResult LetterProblem(AccountMailResult result) => result switch
    {
        AccountMailResult.Refused => Results.BadRequest(new { error = "This link isn't valid anymore. Ask for a new letter." }),
        AccountMailResult.NotAllowed => Problem(OwnAccountResult.NotAllowed),
        _ => Results.Json(new { error = "We can't send letters right now. Try again later or write to us on Discord." }, statusCode: StatusCodes.Status503ServiceUnavailable),
    };

    /// <summary>The answer when a request with the stamp of the session failed. A wrong stamp means that the password was changed after the sign-in.</summary>
    /// <param name="context">The request.</param>
    /// <param name="result">The result, which isn't <see cref="OwnAccountResult.Ok"/>.</param>
    /// <returns>The answer.</returns>
    internal static async Task<IResult> SessionOverOrProblemAsync(HttpContext context, OwnAccountResult result)
    {
        if (result != OwnAccountResult.WrongPassword)
        {
            return Problem(result);
        }

        await context.SignOutAsync(Scheme).ConfigureAwait(false);
        return Results.Json(new { error = "Your session is over. Sign in again." }, statusCode: StatusCodes.Status401Unauthorized);
    }

    private static IResult Problem(OwnAccountResult result) => result == OwnAccountResult.NotAllowed
        ? Results.Json(new { error = "This account can't be opened here." }, statusCode: StatusCodes.Status403Forbidden)
        : Results.Json(new { error = "The account page is not available right now. Please try again later." }, statusCode: StatusCodes.Status503ServiceUnavailable);
}

/// <summary>The sign-in form of the account page.</summary>
/// <param name="Login">The login name.</param>
/// <param name="Password">The password.</param>
public sealed record PlayerLoginRequest(string? Login, string? Password);

/// <summary>The character with which something is done.</summary>
/// <param name="Character">The name.</param>
public sealed record PlayerCharacterRequest(string? Character);

/// <summary>The password, asked again for something important.</summary>
/// <param name="Password">The password.</param>
public sealed record PlayerPasswordRequest(string? Password);

/// <summary>The request for the link to the Telegram bot.</summary>
/// <param name="Language">The language of the page, for the messages.</param>
public sealed record PlayerTelegramRequest(string? Language);

/// <summary>Turns messages about the own characters on or off.</summary>
/// <param name="Service">The service: <c>discord</c> or <c>telegram</c>.</param>
/// <param name="Type">The type of the messages: <c>death</c>, <c>restart</c> or, only for Telegram, <c>level</c>.</param>
/// <param name="Enabled">The new state.</param>
public sealed record PlayerNotificationRequest(string? Service, string? Type, bool Enabled);

/// <summary>The form for a new or not yet confirmed e-mail address.</summary>
/// <param name="Email">The address.</param>
/// <param name="Password">The password.</param>
/// <param name="Language">The language of the page, for the letter.</param>
public sealed record PlayerEmailRequest(string? Email, string? Password, string? Language);

/// <summary>The link of a letter.</summary>
/// <param name="Token">The token of the link.</param>
public sealed record LetterLinkRequest(string? Token);

/// <summary>The form for a forgotten password.</summary>
/// <param name="Account">The login or the e-mail address.</param>
/// <param name="Language">The language of the page, for the letter.</param>
public sealed record RecoveryRequest(string? Account, string? Language);

/// <summary>The new password which is set with the link of a letter.</summary>
/// <param name="Token">The token of the link.</param>
/// <param name="Password">The new password.</param>
/// <param name="PasswordRepeat">The repeated new password.</param>
public sealed record RecoverPasswordRequest(string? Token, string? Password, string? PasswordRepeat);
