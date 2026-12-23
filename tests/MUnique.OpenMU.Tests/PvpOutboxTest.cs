// <copyright file="PvpOutboxTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.IO;
using System.Text.Json;
using MUnique.OpenMU.GameLogic.PvP;

/// <summary>Tests the cursor protocol of the <see cref="PvpOutbox"/> and how it keeps the unread fights.</summary>
[TestFixture]
public class PvpOutboxTest
{
    private readonly Clock _clock = new();
    private string _folder = string.Empty;

    /// <summary>Gives every test a folder of its own.</summary>
    [SetUp]
    public void SetUp() => this._folder = Path.Combine(Path.GetTempPath(), $"pvp-outbox-{Guid.NewGuid():N}");

    /// <summary>Removes the folder of the test.</summary>
    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(this._folder))
        {
            Directory.Delete(this._folder, true);
        }
        else if (File.Exists(this._folder))
        {
            File.Delete(this._folder);
        }
    }

    /// <summary>Only a cursor of the same boot removes data, and only what it acknowledges.</summary>
    [Test]
    public void Delivery()
    {
        var queue = this.CreateOutbox();
        Append(queue, 1, 2);
        var first = queue.Read(Guid.Empty, 0, 0, 0);
        Assert.That(queue.Read(Guid.NewGuid(), 2, 0, 0), Is.EqualTo(first));
        var session = Parse(first).GetProperty("session").GetGuid();
        Assert.That(Fights(queue.Read(session, 1, 0, 0)), Is.EqualTo(new[] { (2, 2) }));
        Assert.That(this.Files(), Has.Length.EqualTo(1));
        Assert.That(Fights(queue.Read(session, 2, 0, 0)), Is.Empty);
        Assert.That(this.Files(), Is.Empty);
    }

    /// <summary>A long backlog is delivered in pages without a gap.</summary>
    [Test]
    public void Pages()
    {
        var queue = this.CreateOutbox();
        Append(queue, Enumerable.Range(1, 250).ToArray());
        var received = new List<(int Number, int Value)>();
        var session = Guid.Empty;
        foreach (var expected in new[] { 100, 100, 50, 0 })
        {
            var page = queue.Read(session, received.Count, 0, 0);
            session = Parse(page).GetProperty("session").GetGuid();
            Assert.That(Fights(page), Has.Count.EqualTo(expected));
            received.AddRange(Fights(page));
        }

        Assert.That(received, Is.EqualTo(Enumerable.Range(1, 250).Select(i => (i, i))));
    }

    /// <summary>Unread fights outlast a restart in their order, received ones don't come back.</summary>
    [Test]
    public void Restart()
    {
        var before = this.CreateOutbox();
        Append(before, 1, 2, 3);
        var session = Parse(before.Read(Guid.Empty, 0, 0, 0)).GetProperty("session").GetGuid();
        before.Read(session, 1, 0, 0);
        this._clock.Now = this._clock.Now.AddDays(29);

        var after = this.CreateOutbox();
        Append(after, 4);
        var batch = after.Read(session, 3, 0, 0);
        Assert.That(Parse(batch).GetProperty("session").GetGuid(), Is.Not.EqualTo(session));
        Assert.That(Parse(batch).GetProperty("latest").GetInt32(), Is.EqualTo(3));
        Assert.That(Lost(batch), Is.Zero);
        Assert.That(Fights(batch), Is.EqualTo(new[] { (1, 2), (2, 3), (3, 4) }));
    }

    /// <summary>Fights which nobody read for 30 days are removed and counted, also when the server was down meanwhile.</summary>
    /// <param name="restart">Whether a new boot finds the expired fights.</param>
    [TestCase(false)]
    [TestCase(true)]
    public void Expiration(bool restart)
    {
        var queue = this.CreateOutbox();
        Append(queue, 1);
        this._clock.Now = this._clock.Now.AddDays(1);
        Append(queue, 2);
        this._clock.Now = this._clock.Now.AddDays(29);
        if (restart)
        {
            queue = this.CreateOutbox();
        }

        var batch = queue.Read(Guid.Empty, 0, 0, 0);
        Assert.That(Lost(batch), Is.EqualTo(1));
        Assert.That(Fights(batch), Is.EqualTo(new[] { (2, 2) }));
        Assert.That(this.Files(), Has.Length.EqualTo(1));
    }

    /// <summary>The oldest fights make room when the size limit is reached.</summary>
    [Test]
    public void SizeLimit()
    {
        var length = JsonSerializer.SerializeToUtf8Bytes(new { value = 1 }, JsonSerializerOptions.Web).Length;
        var queue = new PvpOutbox(this._clock, this._folder, 2 * length);
        Append(queue, 1, 2, 3);
        var batch = queue.Read(Guid.Empty, 0, 0, 0);
        Assert.That(Lost(batch), Is.EqualTo(1));
        Assert.That(Fights(batch), Is.EqualTo(new[] { (2, 2), (3, 3) }));
        Assert.That(this.Files(), Has.Length.EqualTo(2));
    }

    /// <summary>Damaged, missing and incomplete files don't block the fights behind them.</summary>
    [Test]
    public void DamagedFiles()
    {
        Append(this.CreateOutbox(), 1, 2, 3);
        var files = this.Files();
        File.WriteAllText(files[0], "{\"value\":");
        File.WriteAllText(Path.Combine(this._folder, "1.tmp"), "{");
        File.WriteAllText(Path.Combine(this._folder, "note.json"), "{}");

        var queue = this.CreateOutbox();
        File.Delete(files[1]);
        var batch = queue.Read(Guid.Empty, 0, 0, 0);
        Assert.That(Lost(batch), Is.EqualTo(2));
        Assert.That(Fights(batch), Is.EqualTo(new[] { (3, 3) }));
        Assert.That(Directory.GetFiles(this._folder).Select(Path.GetFileName), Is.EquivalentTo(new[] { Path.GetFileName(files[2]), "note.json" }));
    }

    /// <summary>A file which can't be read at the moment is offered later instead of being given up.</summary>
    [Test]
    public void TemporaryReadError()
    {
        var queue = this.CreateOutbox();
        Append(queue, 1, 2);
        using (new FileStream(this.Files()[0], FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var blocked = queue.Read(Guid.Empty, 0, 0, 0);
            Assert.That(Fights(blocked), Is.Empty);
            Assert.That(Lost(blocked), Is.Zero);
        }

        Assert.That(Fights(queue.Read(Guid.Empty, 0, 0, 0)), Is.EqualTo(new[] { (1, 1), (2, 2) }));
    }

    /// <summary>Without a usable folder the fights are still delivered from the memory.</summary>
    [Test]
    public void UnusableFolder()
    {
        File.WriteAllText(this._folder, "A file instead of the folder.");
        var queue = this.CreateOutbox();
        Assert.That(queue.HasUnsaved, Is.False);
        Append(queue, 1);
        Assert.That(queue.HasUnsaved, Is.True);
        var batch = queue.Read(Guid.Empty, 0, 0, 0);
        Assert.That(Fights(batch), Is.EqualTo(new[] { (1, 1) }));
        Assert.That(Fights(queue.Read(Parse(batch).GetProperty("session").GetGuid(), 1, 0, 0)), Is.Empty);
        Assert.That(queue.HasUnsaved, Is.False);
    }

    /// <summary>A summary which can't be encoded is counted as lost and doesn't stop the outbox.</summary>
    [Test]
    public void UnencodableSummary()
    {
        var queue = this.CreateOutbox();
        queue.Append(new { value = float.NaN });
        Append(queue, 1);
        var batch = queue.Read(Guid.Empty, 0, 3, 2);
        Assert.That(Lost(batch), Is.EqualTo(3));
        Assert.That(Parse(batch).GetProperty("errors").GetInt32(), Is.EqualTo(3));
        Assert.That(Fights(batch), Is.EqualTo(new[] { (1, 1) }));
    }

    private static void Append(PvpOutbox queue, params int[] values)
    {
        foreach (var value in values)
        {
            queue.Append(new { value });
        }
    }

    private static JsonElement Parse(byte[] batch) => JsonSerializer.Deserialize<JsonElement>(batch);

    private static int Lost(byte[] batch) => Parse(batch).GetProperty("lost").GetInt32();

    private static List<(int Number, int Value)> Fights(byte[] batch) => Parse(batch).GetProperty("items").EnumerateArray()
        .Select(item => (item.GetProperty("seq").GetInt32(), item.GetProperty("fight").GetProperty("value").GetInt32()))
        .ToList();

    private PvpOutbox CreateOutbox() => new(this._clock, this._folder);

    private string[] Files() => Directory.GetFiles(this._folder).Order(StringComparer.Ordinal).ToArray();

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => this.Now;
    }
}
