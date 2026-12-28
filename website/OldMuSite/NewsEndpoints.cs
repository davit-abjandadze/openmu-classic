namespace OldMu.Site;

using System.Text.Json;
using Microsoft.Extensions.Options;

/// <summary>The news of the home page, the date of the opening and the Twitch channel, which the admin page edits.</summary>
public sealed class NewsContent
{
    /// <summary>Gets or sets the time (UTC) of the opening of the server; the home page counts down to it while it's ahead.</summary>
    public DateTime? OpeningUtc { get; set; }

    /// <summary>Gets or sets the Twitch channel, which the site shows while it's live; empty for none.</summary>
    public string TwitchChannel { get; set; } = string.Empty;

    /// <summary>Gets or sets the posts.</summary>
    public List<NewsPost> Posts { get; set; } = [];
}

/// <summary>A news post, in English, Russian, Georgian and Spanish.</summary>
public sealed class NewsPost
{
    /// <summary>Gets or sets the date (UTC) which the post shows.</summary>
    public DateTime DateUtc { get; set; }

    /// <summary>Gets or sets the English title.</summary>
    public string TitleEn { get; set; } = string.Empty;

    /// <summary>Gets or sets the English text; lines are kept.</summary>
    public string TextEn { get; set; } = string.Empty;

    /// <summary>Gets or sets the Russian title; the English one is shown when it's empty.</summary>
    public string TitleRu { get; set; } = string.Empty;

    /// <summary>Gets or sets the Russian text; the English one is shown when it's empty.</summary>
    public string TextRu { get; set; } = string.Empty;

    /// <summary>Gets or sets the Georgian title; the English one is shown when it's empty.</summary>
    public string TitleKa { get; set; } = string.Empty;

    /// <summary>Gets or sets the Georgian text; the English one is shown when it's empty.</summary>
    public string TextKa { get; set; } = string.Empty;

    /// <summary>Gets or sets the Spanish title; the English one is shown when it's empty.</summary>
    public string TitleEs { get; set; } = string.Empty;

    /// <summary>Gets or sets the Spanish text; the English one is shown when it's empty.</summary>
    public string TextEs { get; set; } = string.Empty;
}

/// <summary>Keeps the news in <c>news.json</c> in the data folder.</summary>
public sealed class NewsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly object _lock = new();
    private readonly string _path;
    private readonly ILogger<NewsStore> _logger;
    private NewsContent _content;

    /// <summary>Initializes a new instance of the <see cref="NewsStore"/> class.</summary>
    /// <param name="options">The site options.</param>
    /// <param name="logger">The logger.</param>
    public NewsStore(IOptions<SiteOptions> options, ILogger<NewsStore> logger)
    {
        this._logger = logger;
        var directory = Path.GetFullPath(options.Value.DataDirectory);
        Directory.CreateDirectory(directory);
        this._path = Path.Combine(directory, "news.json");
        this._content = this.Load();
    }

    /// <summary>Gets the news, the newest post first.</summary>
    /// <returns>A copy of the news.</returns>
    public NewsContent Get()
    {
        lock (this._lock)
        {
            return JsonSerializer.Deserialize<NewsContent>(JsonSerializer.Serialize(this._content, JsonOptions), JsonOptions)!;
        }
    }

    /// <summary>Replaces the news.</summary>
    /// <param name="content">The validated news.</param>
    public void Save(NewsContent content)
    {
        content.Posts = content.Posts.OrderByDescending(p => p.DateUtc).ToList();
        lock (this._lock)
        {
            var temp = this._path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(content, JsonOptions));
            File.Move(temp, this._path, true);
            this._content = content;
        }
    }

    private NewsContent Load()
    {
        try
        {
            if (File.Exists(this._path))
            {
                return JsonSerializer.Deserialize<NewsContent>(File.ReadAllText(this._path), JsonOptions) ?? new();
            }
        }
        catch (Exception ex)
        {
            this._logger.LogError(ex, "Could not read {File}; starting without news.", this._path);
        }

        return new();
    }
}

/// <summary>The endpoints of the news: <c>GET /api/news</c> for the home page, <c>GET /api/stream</c> for all pages, and <c>/api/admin/news</c> for the admin page.</summary>
public static class NewsEndpoints
{
    /// <summary>Posts which the home page shows at most.</summary>
    private const int PublicPostCount = 5;

    private const int MaximumPostCount = 100;
    private const int MaximumTitleLength = 150;
    private const int MaximumTextLength = 5000;

    /// <summary>Maps the endpoints.</summary>
    /// <param name="app">The application.</param>
    public static void MapNewsEndpoints(this WebApplication app)
    {
        app.MapGet("/api/news", (NewsStore store) =>
        {
            var content = store.Get();
            return Results.Ok(new { content.OpeningUtc, posts = content.Posts.Take(PublicPostCount) });
        });

        // Not a part of the news: they must not wait for the answer of Twitch.
        app.MapGet("/api/stream", async (NewsStore store, TwitchStream twitch, CancellationToken cancellationToken) =>
        {
            var channel = store.Get().TwitchChannel ?? string.Empty;
            return Results.Ok(new { channel, live = await twitch.IsLiveAsync(channel, cancellationToken).ConfigureAwait(false) });
        });

        var admin = app.MapGroup("/api/admin/news").RequireAuthorization();
        admin.MapGet(string.Empty, (NewsStore store) => Results.Ok(store.Get()));
        admin.MapPut(string.Empty, (NewsContent content, NewsStore store) =>
        {
            if (Validate(content) is { } error)
            {
                return Results.BadRequest(new { error });
            }

            store.Save(content);
            return Results.Ok(store.Get());
        });
    }

    private static string? Validate(NewsContent content)
    {
        content.Posts ??= [];
        if (content.Posts.Count > MaximumPostCount)
        {
            return $"At most {MaximumPostCount} posts.";
        }

        if (content.OpeningUtc is { } opening)
        {
            content.OpeningUtc = opening.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(opening, DateTimeKind.Utc) : opening.ToUniversalTime();
        }

        if (TwitchStream.ParseChannel(content.TwitchChannel) is not { } channel)
        {
            return "This is not a Twitch channel. Enter its name or its address, e.g. twitch.tv/name.";
        }

        content.TwitchChannel = channel;
        foreach (var post in content.Posts)
        {
            post.TitleEn = post.TitleEn?.Trim() ?? string.Empty;
            post.TitleRu = post.TitleRu?.Trim() ?? string.Empty;
            post.TextEn = post.TextEn?.Trim() ?? string.Empty;
            post.TextRu = post.TextRu?.Trim() ?? string.Empty;
            post.TitleKa = post.TitleKa?.Trim() ?? string.Empty;
            post.TextKa = post.TextKa?.Trim() ?? string.Empty;
            post.TitleEs = post.TitleEs?.Trim() ?? string.Empty;
            post.TextEs = post.TextEs?.Trim() ?? string.Empty;
            post.DateUtc = post.DateUtc.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(post.DateUtc, DateTimeKind.Utc) : post.DateUtc.ToUniversalTime();
            if (post.TitleEn.Length == 0)
            {
                return "Every post needs an English title.";
            }

            if (post.TitleEn.Length > MaximumTitleLength || post.TitleRu.Length > MaximumTitleLength || post.TitleKa.Length > MaximumTitleLength
                || post.TitleEs.Length > MaximumTitleLength)
            {
                return $"A title may have at most {MaximumTitleLength} characters.";
            }

            if (post.TextEn.Length > MaximumTextLength || post.TextRu.Length > MaximumTextLength || post.TextKa.Length > MaximumTextLength
                || post.TextEs.Length > MaximumTextLength)
            {
                return $"A text may have at most {MaximumTextLength} characters.";
            }
        }

        return null;
    }
}
