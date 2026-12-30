namespace OldMu.Site;

using System.Security.Claims;
using System.Text.Json.Nodes;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;

/// <summary>
/// The Global Market (<c>/market</c>): everybody sees the items on sale. Players who are signed in on the account page
/// sell and buy with the character which is in the game at that moment.
/// </summary>
/// <remarks>
/// The site moves no items by itself. The game server of the player does it, and answers with a status.
/// </remarks>
public static class MarketEndpoints
{
    /// <summary>The policy of the rate limiter for the requests of the page.</summary>
    public const string RateLimitPolicy = "market";

    private const int MaximumVersionLength = 64;

    private const int MaximumCurrencies = 20;

    /// <summary>Each action saves the character, so nobody does more of them than a person can.</summary>
    private static readonly PartitionedRateLimiter<string> ActionLimiter = PartitionedRateLimiter.Create<string, string>(
        login => RateLimitPartition.GetFixedWindowLimiter(login, _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));

    /// <summary>Maps the endpoints of the market page.</summary>
    /// <param name="app">The app.</param>
    public static void MapMarketEndpoints(this WebApplication app)
    {
        app.MapGet("/api/market", async (HttpContext context, MarketBoard board, GameServerApi api) =>
        {
            if (await board.ReadAsync(api, context.RequestAborted).ConfigureAwait(false) is not { } market)
            {
                return Unavailable();
            }

            // The browser asks every time, but it gets the list only when something changed.
            context.Response.Headers.CacheControl = "no-cache";
            return Results.Bytes(market.Json, "application/json", entityTag: market.Tag);
        }).RequireRateLimiting(RateLimitPolicy);

        var player = app.MapGroup("/api/market")
            .RequireAuthorization(policy => policy.AddAuthenticationSchemes(PlayerEndpoints.Scheme).RequireAuthenticatedUser())
            .RequireRateLimiting(RateLimitPolicy);
        player.MapGet("/me", async (HttpContext context, GameServerApi api) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var (result, market) = await api.GetOwnMarketAsync(GetLogin(context), GetStamp(context), context.RequestAborted).ConfigureAwait(false);
            return result == OwnAccountResult.Ok ? Results.Ok(market) : await ProblemAsync(context, result).ConfigureAwait(false);
        });

        player.MapPost("/sell", async (MarketSaleRequest request, HttpContext context, GameServerApi api, MarketBoard board, ILogger<MarketBoard> logger) =>
            request is not { ItemId: { } itemId, Version: { Length: > 0 and <= MaximumVersionLength } version, Price: { Count: > 0 and <= MaximumCurrencies } price }
                ? Results.BadRequest(new { error = "Something went wrong. Please try again." })
                : await ActAsync(context, board, logger, "sell", itemId, (login, stamp) => api.SellOnMarketAsync(login, stamp, itemId, version, price, request.Pieces)).ConfigureAwait(false));

        player.MapPost("/buy", async (MarketListingRequest request, HttpContext context, GameServerApi api, MarketBoard board, ILogger<MarketBoard> logger) =>
            await ActAsync(context, board, logger, "buy", request.Id, (login, stamp) => api.BuyOnMarketAsync(login, stamp, request.Id)).ConfigureAwait(false));

        player.MapPost("/take", async (MarketListingRequest request, HttpContext context, GameServerApi api, MarketBoard board, ILogger<MarketBoard> logger) =>
            await ActAsync(context, board, logger, "take", request.Id, (login, stamp) => api.TakeFromMarketAsync(login, stamp, request.Id)).ConfigureAwait(false));
    }

    private static async Task<IResult> ActAsync(HttpContext context, MarketBoard board, ILogger logger, string action, Guid id, Func<string, string, Task<(OwnAccountResult Result, string? Status)>> run)
    {
        var login = GetLogin(context);
        using var permit = ActionLimiter.AttemptAcquire(login);
        if (!permit.IsAcquired)
        {
            return Results.Json(new { error = "Wait a minute and try again." }, statusCode: StatusCodes.Status429TooManyRequests);
        }

        // It isn't cancelled when the player closes the page, because then nobody would know how it ended.
        var (result, status) = await run(login, GetStamp(context)).ConfigureAwait(false);
        board.Forget();
        logger.LogInformation("Market: {Action} {Id} by account {Login} from {Ip}: {Result}, {Status}.", action, id, login, RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress), result, status);
        return result == OwnAccountResult.Ok ? Results.Ok(new { status }) : await ProblemAsync(context, result).ConfigureAwait(false);
    }

    private static string GetLogin(HttpContext context) => context.User.Identity?.Name ?? string.Empty;

    private static string GetStamp(HttpContext context) => context.User.FindFirstValue(PlayerEndpoints.StampClaim) ?? string.Empty;

    private static async Task<IResult> ProblemAsync(HttpContext context, OwnAccountResult result)
    {
        switch (result)
        {
            case OwnAccountResult.WrongPassword:
                // The password was changed after the sign-in.
                await context.SignOutAsync(PlayerEndpoints.Scheme).ConfigureAwait(false);
                return Results.Json(new { error = "Your session is over. Sign in again." }, statusCode: StatusCodes.Status401Unauthorized);
            case OwnAccountResult.NotAllowed:
                return Results.Json(new { error = "This account can't be opened here." }, statusCode: StatusCodes.Status403Forbidden);
            default:
                return Unavailable();
        }
    }

    private static IResult Unavailable()
        => Results.Json(new { error = "The market is not available right now." }, statusCode: StatusCodes.Status503ServiceUnavailable);
}

/// <summary>The form for an item which goes on sale.</summary>
/// <param name="ItemId">The identifier of the item.</param>
/// <param name="Version">The version of the item which the page showed.</param>
/// <param name="Price">The amounts by the keys of the currencies, for all pieces together.</param>
/// <param name="Pieces">The number of pieces of a stack; or <c>null</c>, to sell the whole item.</param>
public sealed record MarketSaleRequest(Guid? ItemId, string? Version, Dictionary<string, int>? Price, int? Pieces);

/// <summary>A listing with which something is done.</summary>
/// <param name="Id">The identifier.</param>
public sealed record MarketListingRequest(Guid Id);
