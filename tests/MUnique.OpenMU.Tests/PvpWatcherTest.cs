// <copyright file="PvpWatcherTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Diagnostics;
using System.Text.Json;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PvP;

/// <summary>Regression tests for the passive combat observer and cursor protocol.</summary>
[TestFixture]
public class PvpWatcherTest
{
    private readonly Clock _clock = new();
    private Player _a = null!;
    private Player _b = null!;
    private PvpWatcher _watch = null!;

    /// <summary>Creates two independent characters on one map.</summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._a = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        this._b = await PlayerTestHelper.CreatePlayerAsync(this._a.GameContext).ConfigureAwait(false);
        this._a.SelectedCharacter!.Id = Guid.NewGuid();
        this._b.SelectedCharacter!.Id = Guid.NewGuid();
        foreach (var player in new[] { this._a, this._b })
        {
            player.IsAlive = true;
            player.Attributes![Stats.CurrentHealth] = 100;
        }

        this._watch = new PvpWatcher(this._clock);
    }

    /// <summary>Counts misses and shield overflow without counting overkill.</summary>
    [Test]
    public void OpenFight()
    {
        this._watch.Hit(this._a, this._b, default, null, 80, 10, false);
        this._watch.Recover(this._b, 5, false, true, false);
        this._watch.Hit(this._a, this._b, new HitInfo(50, 100, DamageAttributes.Critical), null, 85, 10, true);
        var result = JsonSerializer.SerializeToElement(this._watch.Drain().Single(), JsonSerializerOptions.Web);
        var sides = result.GetProperty("sides");
        var skill = sides[0].GetProperty("skills").GetProperty("0");
        Assert.That(skill.GetProperty("misses").GetInt32(), Is.EqualTo(1));
        Assert.That(skill.GetProperty("hp").GetDouble(), Is.EqualTo(85));
        Assert.That(skill.GetProperty("sd").GetDouble(), Is.EqualTo(10));
        Assert.That(sides[1].GetProperty("potion").GetDouble(), Is.EqualTo(5));
        Assert.That(result.GetProperty("winner").GetInt32(), Is.Zero);
        Assert.That(result.ToString(), Does.Not.Contain(this._a.SelectedCharacter!.Id.ToString()));
    }

    /// <summary>Groups rounds into one official result.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public void Match(bool rated)
    {
        var room = new DuelRoom(new DuelArea(), this._a, this._b);
        if (rated)
        {
            room.ReportResultAsync = _ => default;
        }

        this._watch.Duel(room, true);
        for (var i = 0; i < 2; i++)
        {
            this._watch.Hit(this._a, this._b, new HitInfo(100, 0, default), null, 90, 0, true);
        }

        room.ScoreRequester = 2;
        room.State = DuelState.DuelFinished;
        this._watch.Duel(room, false);
        var result = JsonSerializer.SerializeToElement(this._watch.Drain().Single(), JsonSerializerOptions.Web);
        Assert.That(result.GetProperty("mode").GetString(), Is.EqualTo(rated ? "olympiad" : "duel"));
        Assert.That(result.GetProperty("rounds").GetArrayLength(), Is.EqualTo(2));
        Assert.That(result.GetProperty("winner").GetInt32(), Is.Zero);
    }

    /// <summary>Overlapping fights are excluded from clean duels.</summary>
    [Test]
    public async Task GroupAsync()
    {
        var third = await PlayerTestHelper.CreatePlayerAsync(this._a.GameContext).ConfigureAwait(false);
        third.SelectedCharacter!.Id = Guid.NewGuid();
        third.IsAlive = true;
        third.Attributes![Stats.CurrentHealth] = 100;
        this._watch.Hit(this._a, this._b, default, null, 90, 0, false);
        this._watch.Hit(third, this._b, default, null, 90, 0, false);
        this._clock.Now = this._clock.Now.AddSeconds(16);
        var results = this._watch.Drain().Select(x => JsonSerializer.SerializeToElement(x, JsonSerializerOptions.Web)).ToList();
        Assert.That(results, Has.Count.EqualTo(2));
        Assert.That(results.All(r => r.GetProperty("group").GetBoolean() && r.GetProperty("reason").GetString() == "idle"), Is.True);
    }

    /// <summary>Unconfirmed pages replay, old sessions cannot acknowledge a new boot, and expired data drops.</summary>
    [Test]
    public void Delivery()
    {
        var queue = new PvpOutbox(this._clock);
        queue.Append(new { test = true });
        var first = queue.Read(Guid.Empty, 0, 0, 0);
        using var batch = JsonDocument.Parse(first);
        Assert.That(queue.Read(Guid.NewGuid(), 1, 0, 0), Is.EqualTo(first));
        var session = batch.RootElement.GetProperty("session").GetGuid();
        using var empty = JsonDocument.Parse(queue.Read(session, 1, 0, 0));
        Assert.That(empty.RootElement.GetProperty("items").GetArrayLength(), Is.Zero);
        queue.Append(new { test = true });
        this._clock.Now = this._clock.Now.AddMinutes(15);
        using var expired = JsonDocument.Parse(queue.Read(session, 1, 0, 0));
        Assert.That(expired.RootElement.GetProperty("lost").GetInt32(), Is.EqualTo(1));
        var tiny = new PvpOutbox(this._clock, 1);
        tiny.Append(new { test = true });
        using var full = JsonDocument.Parse(tiny.Read(Guid.Empty, 0, 0, 0));
        Assert.That(full.RootElement.GetProperty("lost").GetInt32(), Is.EqualTo(1));
    }

    /// <summary>A summary which can't be encoded is counted as lost and doesn't stop the outbox.</summary>
    [Test]
    public void UnencodableSummary()
    {
        var queue = new PvpOutbox(this._clock);
        queue.Append(new { value = float.NaN });
        queue.Append(new { value = 1 });
        using var batch = JsonDocument.Parse(queue.Read(Guid.Empty, 0, 3, 2));
        var root = batch.RootElement;
        Assert.That(root.GetProperty("lost").GetInt32(), Is.EqualTo(3));
        Assert.That(root.GetProperty("errors").GetInt32(), Is.EqualTo(3));
        Assert.That(root.GetProperty("items").GetArrayLength(), Is.EqualTo(1));
        Assert.That(root.GetProperty("items")[0].GetProperty("seq").GetInt32(), Is.EqualTo(1));
    }

    /// <summary>Projectiles of a dead attacker and late hits right after a kill start no new fight.</summary>
    [Test]
    public void LateHitsAfterKill()
    {
        this._watch.Hit(this._a, this._b, new HitInfo(100, 0, default), null, 90, 0, true);
        this._clock.Now = this._clock.Now.AddSeconds(1);
        this._watch.Hit(this._b, this._a, new HitInfo(10, 0, default), null, 90, 0, false);
        this._a.IsAlive = false;
        this._clock.Now = this._clock.Now.AddSeconds(5);
        this._watch.Hit(this._a, this._b, new HitInfo(10, 0, default), null, 90, 0, false);
        this._watch.Hit(this._b, this._a, new HitInfo(10, 0, default), null, 0, 0, false);
        this._clock.Now = this._clock.Now.AddSeconds(20);
        var results = this._watch.Drain().ToList();
        Assert.That(results, Has.Count.EqualTo(1));
        Assert.That(JsonSerializer.SerializeToElement(results[0], JsonSerializerOptions.Web).GetProperty("reason").GetString(), Is.EqualTo("kill"));
    }

    /// <summary>A player who leaves a rated match loses it instead of producing a result without a winner.</summary>
    [Test]
    public async Task ForfeitAsync()
    {
        var room = new DuelRoom(new DuelArea(), this._a, this._b) { ReportResultAsync = _ => default };
        this._watch.Duel(room, true);
        room.State = DuelState.DuelStarted;
        await room.CancelDuelAsync(this._a).ConfigureAwait(false);
        room.State = DuelState.DuelCancelled;
        this._watch.Duel(room, false);
        var result = JsonSerializer.SerializeToElement(this._watch.Drain().Single(), JsonSerializerOptions.Web);
        Assert.That(result.GetProperty("reason").GetString(), Is.EqualTo("forfeit"));
        Assert.That(result.GetProperty("winner").GetInt32(), Is.EqualTo(1));
    }

    /// <summary>Only effects given by another player are marked as external and assist a running fight.</summary>
    [Test]
    public void ExternalBuffs()
    {
        this._watch.Buff(this._b, 7, true);
        this._watch.Buff(this._b, 8, true);
        this._watch.Buff(this._b, 8, false);
        this._watch.Hit(this._a, this._b, new HitInfo(10, 0, default), null, 90, 0, false);
        this._watch.Buff(this._a, 9, false);
        this._clock.Now = this._clock.Now.AddSeconds(16);
        var result = JsonSerializer.SerializeToElement(this._watch.Drain().Single(), JsonSerializerOptions.Web);
        Assert.That(result.GetProperty("assisted").GetBoolean(), Is.False);
        this._watch.Hit(this._a, this._b, new HitInfo(10, 0, default), null, 90, 0, false);
        this._watch.Buff(this._a, 9, true);
        this._clock.Now = this._clock.Now.AddSeconds(16);
        result = JsonSerializer.SerializeToElement(this._watch.Drain().Single(), JsonSerializerOptions.Web);
        Assert.That(result.GetProperty("assisted").GetBoolean(), Is.True);
    }

    /// <summary>Exercises the actual player hit path with the same workload, with and without observation.</summary>
    [Test]
    [NonParallelizable]
    public async Task CombatPathAsync()
    {
        var saved = PvpWatcher.Current;
        try
        {
            using var process = Process.GetCurrentProcess();
            foreach (var enabled in new[] { false, true })
            {
                PvpWatcher.Current = enabled ? this._watch : null;
                var samples = new double[20000];
                var cpu = process.TotalProcessorTime;
                var allocated = GC.GetTotalAllocatedBytes();
                for (var i = 0; i < samples.Length + 500; i++)
                {
                    this._b.Attributes![Stats.CurrentHealth] = 100;
                    var before = Stopwatch.GetTimestamp();
                    await this._b.ApplyPoisonDamageAsync(this._a, 1).ConfigureAwait(false);
                    if (i >= 500)
                    {
                        samples[i - 500] = Stopwatch.GetElapsedTime(before).TotalMicroseconds;
                    }
                }

                var bytes = GC.GetTotalAllocatedBytes() - allocated;
                var elapsed = process.TotalProcessorTime - cpu;
                Array.Sort(samples);
                TestContext.Out.WriteLine($"Watcher={enabled} p95={samples[19000]}us p99={samples[19800]}us CPU={elapsed.TotalMilliseconds}ms allocated={bytes}");
                Assert.That(this._b.Attributes![Stats.CurrentHealth], Is.EqualTo(99));
            }

            this._watch.Leave(this._b, "map");
            var summary = JsonSerializer.SerializeToElement(this._watch.Drain().Single(), JsonSerializerOptions.Web);
            Assert.That(summary.GetProperty("sides")[0].GetProperty("skills").GetProperty("0").GetProperty("hits").GetInt32(), Is.EqualTo(20500));
        }
        finally
        {
            PvpWatcher.Current = saved;
        }
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => this.Now;
    }
}
