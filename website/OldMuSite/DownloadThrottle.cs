using System.Diagnostics;
using Microsoft.Extensions.Options;

namespace OldMu.Site;

/// <summary>
/// Limits what all downloads of the game files together send per second. The game server shares the
/// line and the 100 Mbit/s network card with the site, and the game data of the Android app is too
/// large for the cache of Cloudflare: without a limit, two or three new phones take the whole line.
/// The photos and videos of the support chats share the same limit.
/// </summary>
public sealed class DownloadThrottle
{
    /// <summary>Unused time which may be caught up on, so that late timers don't lower the speed.</summary>
    private static readonly long MaximumCredit = Stopwatch.Frequency / 10;

    private readonly Lock _lock = new();
    private readonly double _bytesPerSecond;
    private long _nextFree;

    public DownloadThrottle(IOptions<SiteOptions> options)
    {
        this._bytesPerSecond = options.Value.DownloadMegabitsPerSecond * 1_000_000d / 8;
    }

    /// <summary>Whether the request is one for the game files or the files of the support chats, and there is a limit for them.</summary>
    public bool AppliesTo(PathString path)
        => this._bytesPerSecond > 0
           && (path.StartsWithSegments("/updates", StringComparison.OrdinalIgnoreCase)
               || path.StartsWithSegments("/api/support/files", StringComparison.OrdinalIgnoreCase)
               || path.StartsWithSegments("/api/admin/support/files", StringComparison.OrdinalIgnoreCase)
               || path.Equals("/OldMu.zip", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Waits until the bytes may be sent. Each download has one share in the line at a time, so all
    /// running downloads get the same speed.
    /// </summary>
    public Task WaitAsync(int bytes, CancellationToken cancellationToken)
    {
        if (this._bytesPerSecond <= 0)
        {
            return Task.CompletedTask;
        }

        TimeSpan delay;
        lock (this._lock)
        {
            var now = Stopwatch.GetTimestamp();
            this._nextFree = Math.Max(this._nextFree, now - MaximumCredit);
            delay = Stopwatch.GetElapsedTime(now, this._nextFree);
            this._nextFree += (long)(bytes / this._bytesPerSecond * Stopwatch.Frequency);
        }

        return delay > TimeSpan.Zero ? Task.Delay(delay, cancellationToken) : Task.CompletedTask;
    }
}

/// <summary>The response body of a download, which sends its bytes at the speed of the <see cref="DownloadThrottle"/>.</summary>
public sealed class ThrottledStream(Stream inner, HttpResponse response, DownloadThrottle throttle) : Stream
{
    /// <summary>
    /// The bytes for which a download waits at once: small enough that many downloads don't wait long for
    /// their turn, and large enough for few timers (one for every 16 KB took half a processor core).
    /// </summary>
    private const int ShareSize = 128 * 1024;

    private long _written;
    private int _share;

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        while (!buffer.IsEmpty)
        {
            if (this._share == 0)
            {
                // A small file or the end of a large one only takes what is left of it.
                var rest = (response.ContentLength ?? long.MaxValue) - this._written;
                this._share = (int)Math.Clamp(rest, 1, ShareSize);
                await throttle.WaitAsync(this._share, cancellationToken).ConfigureAwait(false);
            }

            var piece = buffer[..Math.Min(buffer.Length, this._share)];
            await inner.WriteAsync(piece, cancellationToken).ConfigureAwait(false);
            this._written += piece.Length;
            this._share -= piece.Length;
            buffer = buffer[piece.Length..];
        }
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => this.WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Write(byte[] buffer, int offset, int count)
        => throw new NotSupportedException("Downloads are only written asynchronously.");

    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

    public override void Flush() => inner.Flush();

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();
}
