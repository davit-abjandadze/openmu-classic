// <copyright file="PvpOutbox.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using System.Text.Json;

/// <summary>Volatile single-consumer outbox. A cursor from another boot never removes data.</summary>
public sealed class PvpOutbox
{
    private readonly Guid _session = Guid.NewGuid();
    private readonly Queue<(long Number, DateTimeOffset Time, byte[] Body)> _items = new();
    private readonly TimeProvider _clock;
    private readonly int _limit;
    private long _sequence;
    private long _offered;
    private long _lost;
    private long _bytes;

    /// <summary>Initializes a new instance of the <see cref="PvpOutbox"/> class.</summary>
    /// <param name="clock">Clock for retention.</param>
    /// <param name="limit">Maximum encoded payload in memory.</param>
    public PvpOutbox(TimeProvider clock, int limit = 32 * 1024 * 1024)
    {
        this._clock = clock;
        this._limit = limit;
    }

    /// <summary>Accepts one detached summary on the background thread.</summary>
    /// <param name="summary">Completed fight.</param>
    public void Append(object summary)
    {
        var time = this._clock.GetUtcNow();
        byte[] body;
        try
        {
            body = JsonSerializer.SerializeToUtf8Bytes(new { seq = this._sequence + 1, fight = summary }, JsonSerializerOptions.Web);
        }
        catch (Exception)
        {
            // One summary which can't be encoded (e.g. a NaN attribute) must not stop the observation.
            this._lost++;
            return;
        }

        this._items.Enqueue((++this._sequence, time, body));
        this._bytes += body.Length;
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
            while (this._items.TryPeek(out var first) && first.Number <= cursor)
            {
                this._bytes -= this._items.Dequeue().Body.Length;
            }
        }

        this.Tick();
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer);
        writer.WriteStartObject();
        writer.WriteString("session", this._session);
        writer.WriteNumber("latest", this._sequence);
        writer.WriteNumber("lost", this._lost + discarded);
        writer.WriteNumber("errors", errors);
        writer.WriteStartArray("items");
        foreach (var item in this._items.Take(100))
        {
            writer.WriteRawValue(item.Body, skipInputValidation: true);
            this._offered = item.Number;
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.Flush();
        return buffer.WrittenSpan.ToArray();
    }

    private void Trim(DateTimeOffset now)
    {
        while (this._items.TryPeek(out var item) && (this._bytes > this._limit || now - item.Time >= TimeSpan.FromMinutes(15)))
        {
            this._bytes -= this._items.Dequeue().Body.Length;
            this._lost++;
        }
    }
}
