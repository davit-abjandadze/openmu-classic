// <copyright file="PvpOutbox.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using System.Globalization;
using System.IO;
using System.Text.Json;

/// <summary>
/// Single-consumer outbox which keeps every unread fight in a file of its own, so that the fights outlast
/// a restart of the server and a receiver which is switched off.
/// </summary>
/// <remarks>
/// The session and the numbers belong to one boot, a cursor from another boot never removes data. The unread
/// fights of earlier boots are offered again under new numbers. So a fight may be delivered twice when the
/// server stops between the delivery and its acknowledgement; the receiver recognizes it by the id of the fight.
/// </remarks>
public sealed class PvpOutbox
{
    /// <summary>The most encoded fights to keep. A fight takes about 4 KB, so this is only reached by a malfunction.</summary>
    private const long DefaultLimit = 128 * 1024 * 1024;

    /// <summary>The most encoded fights to keep in memory while they can't be saved.</summary>
    private const long UnsavedLimit = 32 * 1024 * 1024;

    private const int PageSize = 100;
    private const int TimeDigits = 13;
    private const string Extension = ".json";
    private const string TemporaryExtension = ".tmp";

    /// <summary>The receiver keeps the details of a fight for the same time.</summary>
    private static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    private readonly Guid _session = Guid.NewGuid();
    private readonly LinkedList<Item> _items = new();
    private readonly TimeProvider _clock;
    private readonly string _folder;
    private readonly long _limit;
    private long _sequence;
    private long _offered;
    private long _lost;
    private long _bytes;
    private long _unsavedBytes;

    /// <summary>Initializes a new instance of the <see cref="PvpOutbox"/> class with the unread fights of earlier boots.</summary>
    /// <param name="clock">Clock for retention.</param>
    /// <param name="folder">Folder which belongs to this outbox alone.</param>
    /// <param name="limit">Maximum size of all encoded fights.</param>
    public PvpOutbox(TimeProvider clock, string folder, long limit = DefaultLimit)
    {
        this._clock = clock;
        this._folder = folder;
        this._limit = limit;
        try
        {
            this.LoadUnread();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Without the folder the fights stay in memory, see HasUnsaved.
        }

        this.Tick();
    }

    /// <summary>Gets a value indicating whether there are fights which couldn't be saved and get lost with a restart.</summary>
    public bool HasUnsaved => this._unsavedBytes > 0;

    /// <summary>Accepts one detached summary on the background thread.</summary>
    /// <param name="summary">Completed fight.</param>
    public void Append(object summary)
    {
        var time = this._clock.GetUtcNow();
        byte[] body;
        try
        {
            body = JsonSerializer.SerializeToUtf8Bytes(summary, JsonSerializerOptions.Web);
        }
        catch (Exception)
        {
            // One summary which can't be encoded (e.g. a NaN attribute) must not stop the observation.
            this._lost++;
            return;
        }

        var path = Path.Combine(this._folder, string.Create(CultureInfo.InvariantCulture, $"{time.ToUnixTimeMilliseconds():D13}-{this._sequence + 1:D10}{Extension}"));
        var isSaved = TrySave(path, body);
        if (!isSaved && this._unsavedBytes + body.Length > UnsavedLimit)
        {
            this._lost++;
            return;
        }

        this.Add(time, path, body.Length, isSaved ? null : body);
        this.Trim(time);
    }

    /// <summary>Expires data even while disconnected.</summary>
    public void Tick() => this.Trim(this._clock.GetUtcNow());

    /// <summary>Returns the oldest page after acknowledging a committed local cursor.</summary>
    /// <param name="session">Previously committed session.</param>
    /// <param name="cursor">Previously committed sequence.</param>
    /// <param name="errors">Cumulative observations which failed with an exception.</param>
    /// <param name="discarded">Cumulative fights the observer discarded before they reached the outbox.</param>
    /// <returns>One JSON response with up to 100 fights.</returns>
    public byte[] Read(Guid session, long cursor, long errors, long discarded)
    {
        if (session == this._session && cursor <= this._offered)
        {
            while (this._items.First is { } first && first.Value.Number <= cursor)
            {
                this.Remove(first);
            }
        }

        this.Tick();
        var page = this.LoadPage();
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer);
        writer.WriteStartObject();
        writer.WriteString("session", this._session);
        writer.WriteNumber("latest", this._sequence);
        writer.WriteNumber("lost", this._lost + discarded);
        writer.WriteNumber("errors", errors);
        writer.WriteStartArray("items");
        foreach (var (number, body) in page)
        {
            writer.WriteStartObject();
            writer.WriteNumber("seq", number);
            writer.WritePropertyName("fight");
            writer.WriteRawValue(body, skipInputValidation: true);
            writer.WriteEndObject();
            this._offered = number;
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.Flush();
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>A file gets its final name only when it's complete, so a crash leaves no half written fight.</summary>
    private static bool TrySave(string path, byte[] body)
    {
        var temporary = Path.ChangeExtension(path, TemporaryExtension);
        try
        {
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write))
            {
                file.Write(body);
                file.Flush(flushToDisk: true);
            }

            File.Move(temporary, path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(temporary);
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The next boot offers the fight again or expires it.
        }
    }

    private void LoadUnread()
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(this._folder);
        }
        else
        {
            Directory.CreateDirectory(this._folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var folder = new DirectoryInfo(this._folder);
        foreach (var incomplete in folder.GetFiles("*" + TemporaryExtension))
        {
            TryDelete(incomplete.FullName);
        }

        // The names begin with the time, so their order is the order of the fights.
        foreach (var file in folder.GetFiles("*" + Extension).OrderBy(file => file.Name, StringComparer.Ordinal))
        {
            if (file.Name.IndexOf('-') == TimeDigits
                && long.TryParse(file.Name.AsSpan(0, TimeDigits), NumberStyles.None, CultureInfo.InvariantCulture, out var milliseconds))
            {
                this.Add(DateTimeOffset.FromUnixTimeMilliseconds(milliseconds), file.FullName, file.Length, null);
            }
        }
    }

    /// <summary>
    /// Loads the oldest fights. A missing or damaged file is given up, because it would block the receiver forever.
    /// Any other error may pass (e.g. too many open files), so the rest is left for the next request.
    /// </summary>
    private List<(long Number, byte[] Body)> LoadPage()
    {
        var page = new List<(long Number, byte[] Body)>();
        var next = this._items.First;
        while (next is { } node && page.Count < PageSize)
        {
            next = node.Next;
            try
            {
                var body = node.Value.UnsavedBody ?? File.ReadAllBytes(node.Value.Path);
                using var validation = JsonDocument.Parse(body);
                page.Add((node.Value.Number, body));
            }
            catch (Exception ex) when (ex is JsonException or FileNotFoundException or DirectoryNotFoundException)
            {
                this.Remove(node);
                this._lost++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                break;
            }
        }

        return page;
    }

    private void Add(DateTimeOffset time, string path, long length, byte[]? unsavedBody)
    {
        this._items.AddLast(new Item(++this._sequence, time, path, length, unsavedBody));
        this._bytes += length;
        this._unsavedBytes += unsavedBody?.Length ?? 0;
    }

    private void Remove(LinkedListNode<Item> node)
    {
        this._items.Remove(node);
        this._bytes -= node.Value.Length;
        if (node.Value.UnsavedBody is { } body)
        {
            this._unsavedBytes -= body.Length;
        }
        else
        {
            TryDelete(node.Value.Path);
        }
    }

    private void Trim(DateTimeOffset now)
    {
        while (this._items.First is { } first && (this._bytes > this._limit || now - first.Value.Time >= Retention))
        {
            this.Remove(first);
            this._lost++;
        }
    }

    private sealed record Item(long Number, DateTimeOffset Time, string Path, long Length, byte[]? UnsavedBody);
}
