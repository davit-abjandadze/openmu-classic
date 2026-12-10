namespace OldMu.Site;

using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

/// <summary>A crash report of the Android app (its CrashReports class), as the admin page lists it.</summary>
public sealed class CrashReport
{
    /// <summary>Gets or sets the id, which is also the file name.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets when the website received it (UTC).</summary>
    public DateTime ReceivedUtc { get; set; }

    /// <summary>Gets or sets when the app crashed, as the phone says (UTC).</summary>
    public DateTime? CrashedUtc { get; set; }

    /// <summary>Gets or sets the kind: native, java or anr.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the version of the app which crashed, from the report's first line.</summary>
    public string App { get; set; } = string.Empty;

    /// <summary>Gets or sets the phone's maker and model.</summary>
    public string Device { get; set; } = string.Empty;

    /// <summary>Gets or sets the Android version.</summary>
    public string Android { get; set; } = string.Empty;

    /// <summary>Gets or sets the phone's first ABI.</summary>
    public string Abi { get; set; } = string.Empty;

    /// <summary>Gets or sets the line which tells crashes apart: the crashing place or the exception.</summary>
    public string Signature { get; set; } = string.Empty;

    /// <summary>Gets or sets the report's text; the list leaves it out.</summary>
    public string? Text { get; set; }
}

/// <summary>Keeps the crash reports in <c>crash-reports/</c> of the data folder, one file each, the newest few hundred.</summary>
public sealed class CrashReportStore
{
    private const int MaximumReports = 500;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly object _lock = new();
    private readonly string _directory;
    private readonly List<CrashReport> _reports;

    /// <summary>Initializes a new instance of the <see cref="CrashReportStore"/> class.</summary>
    /// <param name="options">The site options.</param>
    /// <param name="logger">The logger.</param>
    public CrashReportStore(IOptions<SiteOptions> options, ILogger<CrashReportStore> logger)
    {
        this._directory = Path.Combine(Path.GetFullPath(options.Value.DataDirectory), "crash-reports");
        Directory.CreateDirectory(this._directory);
        this._reports = [];
        foreach (var file in Directory.EnumerateFiles(this._directory, "*.json"))
        {
            try
            {
                var report = JsonSerializer.Deserialize<CrashReport>(File.ReadAllText(file), JsonOptions);
                if (report is not null)
                {
                    report.Text = null;
                    this._reports.Add(report);
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                logger.LogWarning(ex, "Could not read the crash report {File}.", file);
            }
        }

        this._reports.Sort((a, b) => b.ReceivedUtc.CompareTo(a.ReceivedUtc));
    }

    /// <summary>Gets the reports without their text, the newest first.</summary>
    /// <returns>Copies of the reports.</returns>
    public List<CrashReport> List()
    {
        lock (this._lock)
        {
            return this._reports.Select(Copy).ToList();
        }
    }

    /// <summary>Gets a report with its text.</summary>
    /// <param name="id">The report's id.</param>
    /// <returns>The report, or null.</returns>
    public CrashReport? Get(string id)
    {
        lock (this._lock)
        {
            if (this._reports.All(r => r.Id != id))
            {
                return null;
            }

            return JsonSerializer.Deserialize<CrashReport>(File.ReadAllText(this.PathOf(id)), JsonOptions);
        }
    }

    /// <summary>Adds a report; the oldest go when there are too many.</summary>
    /// <param name="report">The validated report with its text.</param>
    public void Add(CrashReport report)
    {
        lock (this._lock)
        {
            var temp = this.PathOf(report.Id) + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(report, JsonOptions));
            File.Move(temp, this.PathOf(report.Id), true);
            this._reports.Insert(0, Copy(report));
            while (this._reports.Count > MaximumReports)
            {
                this.DeleteFile(this._reports[^1].Id);
                this._reports.RemoveAt(this._reports.Count - 1);
            }
        }
    }

    /// <summary>Deletes reports.</summary>
    /// <param name="ids">The ids; all reports when it's null.</param>
    public void Delete(IReadOnlyCollection<string>? ids)
    {
        lock (this._lock)
        {
            foreach (var report in this._reports.Where(r => ids is null || ids.Contains(r.Id)).ToList())
            {
                this.DeleteFile(report.Id);
                this._reports.Remove(report);
            }
        }
    }

    private static CrashReport Copy(CrashReport report) => new()
    {
        Id = report.Id,
        ReceivedUtc = report.ReceivedUtc,
        CrashedUtc = report.CrashedUtc,
        Kind = report.Kind,
        App = report.App,
        Device = report.Device,
        Android = report.Android,
        Abi = report.Abi,
        Signature = report.Signature,
    };

    private string PathOf(string id) => Path.Combine(this._directory, id + ".json");

    private void DeleteFile(string id)
    {
        try
        {
            File.Delete(this.PathOf(id));
        }
        catch (IOException)
        {
            // It goes from the list all the same; a leftover file comes back at the next start.
        }
    }
}

/// <summary>
/// <c>POST /api/crash-reports</c>, where the Android app sends its crash reports, and <c>/api/admin/crash-reports</c>
/// for the admin page.
/// </summary>
public static partial class CrashReportEndpoints
{
    private const int MaximumBodyBytes = 128 * 1024;
    private const int MaximumTextLength = 64 * 1024;
    private const int MaximumFieldLength = 100;
    private const int MaximumSignatureLength = 200;

    private static readonly string[] Kinds = ["native", "java", "anr"];

    /// <summary>Maps the endpoints.</summary>
    /// <param name="app">The application.</param>
    public static void MapCrashReportEndpoints(this WebApplication app)
    {
        app.MapPost("/api/crash-reports", async (HttpContext context, CrashReportStore store) =>
        {
            var sizeFeature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (sizeFeature is { IsReadOnly: false })
            {
                sizeFeature.MaxRequestBodySize = MaximumBodyBytes;
            }

            CrashReportRequest? request;
            try
            {
                request = await context.Request.ReadFromJsonAsync<CrashReportRequest>(context.RequestAborted).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is JsonException or BadHttpRequestException or InvalidOperationException)
            {
                return Results.BadRequest(new { error = "Not a crash report." });
            }

            if (request is null || !Kinds.Contains(request.Kind) || string.IsNullOrWhiteSpace(request.Report))
            {
                return Results.BadRequest(new { error = "Not a crash report." });
            }

            var text = request.Report.Length > MaximumTextLength ? request.Report[..MaximumTextLength] : request.Report;
            var report = new CrashReport
            {
                Id = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}"[..30],
                ReceivedUtc = DateTime.UtcNow,
                CrashedUtc = request.Time is { } time ? time.ToUniversalTime() : null,
                Kind = request.Kind,
                App = Field(AppLine().Match(text) is { Success: true } match ? match.Groups[1].Value : string.Empty),
                Device = Field(request.Device),
                Android = Field(request.Android),
                Abi = Field(request.Abi),
                Signature = SignatureOf(request.Kind, text),
                Text = text,
            };
            store.Add(report);
            return Results.Ok(new { id = report.Id });
        }).RequireRateLimiting("crash-report");

        var admin = app.MapGroup("/api/admin/crash-reports").RequireAuthorization();
        admin.MapGet(string.Empty, (CrashReportStore store) => Results.Ok(store.List()));
        admin.MapGet("/{id}", (string id, CrashReportStore store) => store.Get(id) is { } report ? Results.Ok(report) : Results.NotFound());
        admin.MapDelete("/{id}", (string id, CrashReportStore store) =>
        {
            store.Delete([id]);
            return Results.Ok();
        });
        admin.MapDelete(string.Empty, (CrashReportStore store) =>
        {
            store.Delete(null);
            return Results.Ok();
        });
    }

    private static string Field(string? value)
    {
        value = (value ?? string.Empty).Trim();
        return value.Length > MaximumFieldLength ? value[..MaximumFieldLength] : value;
    }

    // Native: the first frame in the game's library (else the crashing place); Java: the exception line; ANR: the kind.
    private static string SignatureOf(string kind, string text)
    {
        var lines = text.Split('\n').Select(l => l.Trim()).ToList();
        string? signature = kind switch
        {
            "native" => lines.FirstOrDefault(l => l.StartsWith('#') && l.Contains("libmain.so", StringComparison.Ordinal))
                        ?? lines.SkipWhile(l => l != "stack:").Skip(1).FirstOrDefault(),
            "java" => lines.SkipWhile(l => !l.StartsWith("thread ", StringComparison.Ordinal)).Skip(1).FirstOrDefault(l => l.Length > 0),
            _ => "ANR",
        };
        if (kind == "native" && signature is not null && NativeFrame().Match(signature) is { Success: true } frame)
        {
            // "#3 0x7a1b2c libmain.so+0x1234 (Name)": the library and the function, which stay the same from one run
            // and one build to the next; the offset only where the function has no name.
            signature = frame.Groups[3].Success
                ? $"{frame.Groups[1].Value} {frame.Groups[3].Value}"
                : $"{frame.Groups[1].Value}+{frame.Groups[2].Value}";
        }

        signature = (signature ?? string.Empty).Trim();
        return signature.Length > MaximumSignatureLength ? signature[..MaximumSignatureLength] : signature;
    }

    [GeneratedRegex(@"^app ([^\n]+)")]
    private static partial Regex AppLine();

    [GeneratedRegex(@"^#\d+\s+0x[0-9a-f]+\s+(\S+?)\+(0x[0-9a-f]+)(?:\s+\((.+)\))?$")]
    private static partial Regex NativeFrame();

    private sealed record CrashReportRequest(string Kind, string? Device, string? Android, string? Abi, DateTime? Time, string Report);
}
