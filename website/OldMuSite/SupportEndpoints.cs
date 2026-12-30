namespace OldMu.Site;

using Microsoft.AspNetCore.Authentication;

/// <summary>
/// The support messenger: visitors write to the staff in a small window on all pages (<c>/api/support</c>), and the staff
/// answers on the admin page (<c>/api/admin/support</c>) or in Telegram (see <see cref="SupportTelegramBot"/>).
/// </summary>
/// <remarks>
/// Nobody has to sign in, because many write when just that doesn't work. A cookie keeps the chat; it's set with the first
/// message, so visitors who don't write get none.
/// </remarks>
public static class SupportEndpoints
{
    /// <summary>The policy which limits how much one address writes.</summary>
    public const string WriteRateLimitPolicy = "support-write";

    /// <summary>The policy which limits how often one address reads: an open window asks every few seconds.</summary>
    public const string ReadRateLimitPolicy = "support-read";

    private const string CookieName = "oldmu_support";
    private const int MaximumTextLength = 1000;
    private const int MaximumNameLength = 30;

    /// <summary>The longest answer of the staff; Telegram has nothing longer either.</summary>
    private const int MaximumAnswerLength = 4096;

    private static readonly string[] Languages = ["en", "ru", "ka", "es"];

    /// <summary>Maps the endpoints.</summary>
    /// <param name="app">The application.</param>
    public static void MapSupportEndpoints(this WebApplication app)
    {
        app.MapGet("/api/support", (HttpContext context, SupportStore store) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(ToView(store.Get(context.Request.Cookies[CookieName])));
        }).RequireRateLimiting(ReadRateLimitPolicy);

        app.MapPost("/api/support", async (SupportRequest request, HttpContext context, SupportStore store, TelegramNotifier telegram) =>
        {
            var text = request.Text?.Trim() ?? string.Empty;
            if (text.Length is 0 or > MaximumTextLength)
            {
                return Results.BadRequest(new { error = "Write a message with up to 1000 characters." });
            }

            var login = (await context.AuthenticateAsync(PlayerEndpoints.Scheme).ConfigureAwait(false)).Principal?.Identity?.Name;
            var name = OneLine(request.Name, MaximumNameLength);
            var language = Languages.Contains(request.Language) ? request.Language! : Languages[0];
            var chat = store.AddFromVisitor(context.Request.Cookies[CookieName], text, login, name, language);
            context.Response.Cookies.Append(CookieName, chat.Id, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Secure = context.Request.IsHttps,
                MaxAge = TimeSpan.FromDays(90),
            });
            telegram.SupportMessage(chat, text, OneLine(request.Page, 200));
            return Results.Ok(ToView(chat));
        }).RequireRateLimiting(WriteRateLimitPolicy);

        var admin = app.MapGroup("/api/admin/support").RequireAuthorization();
        admin.MapGet(string.Empty, (SupportStore store) => Results.Ok(new
        {
            chats = store.GetAll().Select(c => new { c.Code, c.LoginName, c.Name, c.Language, waiting = IsWaiting(c), messages = c.Messages.Select(ToView) }),
        }));

        admin.MapPost("/{code}", (string code, SupportAnswerRequest request, SupportStore store) =>
        {
            var text = request.Text?.Trim() ?? string.Empty;
            return text.Length is 0 or > MaximumAnswerLength
                ? Results.BadRequest(new { error = $"Write an answer with up to {MaximumAnswerLength} characters." })
                : Done(store.AddAnswer(code, text));
        });
        admin.MapPost("/{code}/close", (string code, SupportStore store) => Done(store.Close(code)));
        admin.MapDelete("/{code}", (string code, SupportStore store) => Done(store.Delete(code)));

        static IResult Done(bool found) => found ? Results.Ok(new { }) : Results.NotFound(new { error = "This chat doesn't exist anymore." });
    }

    /// <summary>Checks whether a visitor waits for an answer.</summary>
    private static bool IsWaiting(SupportChat chat) => !chat.Closed && !chat.Messages[^1].FromStaff;

    private static object ToView(SupportChat? chat) => new { messages = (chat?.Messages ?? []).Select(ToView) };

    private static object ToView(SupportMessage message) => new { message.FromStaff, message.Text, message.SentUtc };

    /// <summary>Makes one short line of a text; <c>null</c> if nothing is left.</summary>
    private static string? OneLine(string? text, int maximumLength)
    {
        var line = new string((text ?? string.Empty).Where(c => !char.IsControl(c)).Take(maximumLength).ToArray()).Trim();
        return line.Length > 0 ? line : null;
    }
}

/// <summary>A message of a visitor.</summary>
/// <param name="Text">The text.</param>
/// <param name="Name">The name of the character, if the visitor entered it.</param>
/// <param name="Page">The page on which it was written.</param>
/// <param name="Language">The language of this page.</param>
internal sealed record SupportRequest(string? Text, string? Name, string? Page, string? Language);

/// <summary>An answer of the staff.</summary>
/// <param name="Text">The text.</param>
internal sealed record SupportAnswerRequest(string? Text);
