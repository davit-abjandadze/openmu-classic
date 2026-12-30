namespace OldMu.Site;

using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

/// <summary>A photo or a video in a support chat.</summary>
public sealed class SupportFile
{
    /// <summary>Gets or sets the identifier, which is also the name of the file on the disk.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the type as a file extension, e.g. <c>jpg</c>; found out by the content.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Gets or sets the size in bytes.</summary>
    public long Size { get; set; }

    /// <summary>Gets a value indicating whether it's a video.</summary>
    [JsonIgnore]
    public bool IsVideo => this.Type is "mp4" or "mov" or "webm";

    /// <summary>Gets the content type for the browser. Browsers play a mov like the mp4 which it nearly is, but not under its own type.</summary>
    [JsonIgnore]
    public string ContentType => this.Type switch
    {
        "jpg" => "image/jpeg",
        "mov" => "video/mp4",
        _ => $"{(this.IsVideo ? "video" : "image")}/{this.Type}",
    };
}

/// <summary>Keeps the photos and videos of the support chats in the folder <c>support-files</c> of the data folder.</summary>
/// <remarks>The <see cref="SupportStore"/> knows which file belongs to which chat, and deletes the files with their messages.</remarks>
public sealed class SupportFiles
{
    /// <summary>The largest photo; Telegram takes no larger one as a photo.</summary>
    public const long MaximumPhotoSize = 10_000_000;

    /// <summary>The largest video; a Telegram bot can't send a larger file.</summary>
    public const long MaximumVideoSize = 50_000_000;

    /// <summary>The space for all files together, so that nobody can fill the disk; the oldest go first.</summary>
    private const long MaximumTotalSize = 2_000_000_000;

    private readonly Lock _lock = new();
    private readonly DirectoryInfo _directory;

    /// <summary>Initializes a new instance of the <see cref="SupportFiles"/> class.</summary>
    /// <param name="options">The site options.</param>
    public SupportFiles(IOptions<SiteOptions> options)
    {
        this._directory = Directory.CreateDirectory(Path.Combine(Path.GetFullPath(options.Value.DataDirectory), "support-files"));
    }

    /// <summary>Gets the path of a file. It may be gone already, see <see cref="MaximumTotalSize"/>.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The path.</returns>
    public string GetPath(SupportFile file) => Path.Combine(this._directory.FullName, file.Id);

    /// <summary>Saves a file.</summary>
    /// <param name="content">The content.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file; <c>null</c> if it's no photo or video which a browser shows, or too large.</returns>
    public async Task<SupportFile?> SaveAsync(Stream content, CancellationToken cancellationToken)
    {
        var buffer = new byte[128 * 1024];
        var read = await content.ReadAtLeastAsync(buffer, 12, false, cancellationToken).ConfigureAwait(false);
        if (GetFileType(buffer.AsSpan(0, read)) is not { } type)
        {
            return null;
        }

        var file = new SupportFile { Id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)), Type = type };
        var maximumSize = file.IsVideo ? MaximumVideoSize : MaximumPhotoSize;
        var isSaved = false;
        try
        {
            await using (var target = new FileStream(this.GetPath(file), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                while (read > 0)
                {
                    file.Size += read;
                    if (file.Size > maximumSize)
                    {
                        return null;
                    }

                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    read = await content.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                }
            }

            isSaved = true;
        }
        finally
        {
            if (!isSaved)
            {
                this.Delete(file.Id);
            }
        }

        this.MakeSpace();
        return file;
    }

    /// <summary>Deletes a file; does nothing if there is none (anymore).</summary>
    /// <param name="id">The identifier of the file.</param>
    public void Delete(string id)
    {
        try
        {
            File.Delete(Path.Combine(this._directory.FullName, id));
        }
        catch (IOException)
        {
            // Somebody still loads it (only Windows refuses that). The next start of the site deletes it.
        }
    }

    /// <summary>Deletes all files which belong to no message, e.g. because the site stopped in between.</summary>
    /// <param name="ids">The identifiers of the files to keep.</param>
    public void DeleteAllExcept(IReadOnlySet<string> ids)
    {
        foreach (var file in this._directory.EnumerateFiles().Where(f => !ids.Contains(f.Name)))
        {
            this.Delete(file.Name);
        }
    }

    /// <summary>
    /// Finds out the type by the first bytes, because the name and the type which the sender tells can be anything.
    /// </summary>
    private static string? GetFileType(ReadOnlySpan<byte> start)
    {
        if (start.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return "jpg";
        }

        if (start.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return "png";
        }

        if (start.StartsWith((ReadOnlySpan<byte>)[0x1A, 0x45, 0xDF, 0xA3]))
        {
            return "webm";
        }

        if (start.Length < 12)
        {
            return null;
        }

        if (start.StartsWith("RIFF"u8) && start[8..].StartsWith("WEBP"u8))
        {
            return "webp";
        }

        // The photos of iPhones (heic) and avif are the same kind of file as a mp4, but not every browser and Telegram show them.
        var brand = start[8..12];
        return !start[4..].StartsWith("ftyp"u8) || brand.StartsWith("hei"u8) || brand.StartsWith("hev"u8) || brand.StartsWith("mif"u8) || brand.StartsWith("msf"u8) || brand.StartsWith("avi"u8)
            ? null
            : brand.StartsWith("qt"u8) ? "mov" : "mp4";
    }

    private void MakeSpace()
    {
        lock (this._lock)
        {
            var files = this._directory.EnumerateFiles().OrderBy(f => f.LastWriteTimeUtc).ToList();
            var total = files.Sum(f => f.Length);
            foreach (var file in files.TakeWhile(_ => total > MaximumTotalSize))
            {
                total -= file.Length;
                this.Delete(file.Name);
            }
        }
    }
}

/// <summary>A file which goes out at the speed of the <see cref="DownloadThrottle"/>, so that a video for Telegram doesn't slow down the game.</summary>
internal sealed class ThrottledFileContent(string path, DownloadThrottle throttle) : HttpContent
{
    /// <inheritdoc />
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => this.SerializeToStreamAsync(stream, context, CancellationToken.None);

    /// <inheritdoc />
    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var buffer = new byte[128 * 1024];
        while (await file.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) is > 0 and var read)
        {
            await throttle.WaitAsync(read, cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    protected override bool TryComputeLength(out long length)
    {
        length = new FileInfo(path).Length;
        return true;
    }
}
