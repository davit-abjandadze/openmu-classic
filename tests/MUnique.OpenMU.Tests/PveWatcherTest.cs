// <copyright file="PveWatcherTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Diagnostics;
using System.Text.Json;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PvP;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>Tests the passive observer of the damage to monsters.</summary>
[TestFixture]
public class PveWatcherTest
{
    private const short MonsterNumber = 304;

    private readonly Clock _clock = new();
    private Player _player = null!;
    private Monster _monster = null!;
    private PveWatcher _watch = null!;

    /// <summary>Creates a character and a monster on the same map.</summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        this._player.SelectedCharacter!.Id = Guid.NewGuid();
        this._player.SelectedCharacter.Name = "Hunter";
        this._monster = await this.CreateMonsterAsync(MonsterNumber, new Mock<INpcIntelligence>().Object).ConfigureAwait(false);
        this._player.CurrentMap = this._monster.CurrentMap;
        this._watch = new PveWatcher(this._clock);
    }

    /// <summary>The full damage of a hit and the health which the monster really lost are counted apart, and pauses don't count as fighting.</summary>
    [Test]
    public void DamageAndTime()
    {
        this.Attack(1000, 5000, 41);
        this.Attack(0, 4000);
        this.Attack(1000, 300, killed: true);
        this._clock.Now = this._clock.Now.AddSeconds(4);
        this.Attack(1000, 5000);

        var hunt = this.TakeHunts().Single();
        var prey = hunt.GetProperty("monsters").GetProperty("304");
        Assert.That(hunt.GetProperty("name").GetString(), Is.EqualTo("Hunter"));
        Assert.That(hunt.GetProperty("seconds").GetDouble(), Is.EqualTo(42));
        Assert.That(prey.GetProperty("name").GetString(), Is.EqualTo("Witch Queen"));
        Assert.That(prey.GetProperty("hits").GetInt32(), Is.EqualTo(43));
        Assert.That(prey.GetProperty("misses").GetInt32(), Is.EqualTo(1));
        Assert.That(prey.GetProperty("damage").GetDouble(), Is.EqualTo(43000));
        Assert.That(prey.GetProperty("dealt").GetDouble(), Is.EqualTo(42300));
        Assert.That(prey.GetProperty("kills").GetInt32(), Is.EqualTo(1));
    }

    /// <summary>Poison counts as damage but not as a hit; summoned monsters and reflected damage are only listed.</summary>
    [Test]
    public void DamageWithoutOwnHit()
    {
        this._watch.Hit(this._player, this._monster, new HitInfo(70, 0, DamageAttributes.Poison), null, 5000, false, false);
        Assert.That(this._watch.Drain(true), Is.Empty);

        this.Attack(100, 5000, 40);
        this._watch.Hit(this._player, this._monster, new HitInfo(70, 0, DamageAttributes.Poison), null, 5000, false, false);
        this._watch.Hit(this._player, this._monster, new HitInfo(80, 0, DamageAttributes.Reflected), null, 5000, false, false);
        this._watch.Hit(this._player, this._monster, new HitInfo(90, 0, default), null, 5000, true, true);

        var hunt = this.TakeHunts().Single();
        var prey = hunt.GetProperty("monsters").GetProperty("304");
        Assert.That(prey.GetProperty("hits").GetInt32(), Is.EqualTo(40));
        Assert.That(prey.GetProperty("damage").GetDouble(), Is.EqualTo(4000));
        Assert.That(prey.GetProperty("dealt").GetDouble(), Is.EqualTo(4070));
        Assert.That(prey.GetProperty("kills").GetInt32(), Is.Zero);
        foreach (var (key, dealt) in new[] { ("-1", 80), ("-2", 90), ("-3", 70) })
        {
            Assert.That(hunt.GetProperty("skills").GetProperty(key).GetProperty("dealt").GetDouble(), Is.EqualTo(dealt), key);
        }
    }

    /// <summary>The bonus of the paid buff doesn't count, because the report compares the classes.</summary>
    [Test]
    public void DamageWithoutThePaidBonus()
    {
        for (var i = 0; i < 40; i++)
        {
            this._clock.Now = this._clock.Now.AddSeconds(1);
            this._watch.Hit(this._player, this._monster, new HitInfo(1200, 0, default, OwnDamage: 1000), null, 5000, false, false);
        }

        var prey = this.TakeHunts().Single().GetProperty("monsters").GetProperty("304");
        Assert.That(prey.GetProperty("damage").GetDouble(), Is.EqualTo(40_000));
        Assert.That(prey.GetProperty("dealt").GetDouble(), Is.EqualTo(40_000));
    }

    /// <summary>A hunt ends after 15 minutes, after a longer rest and when the resets change, and one with little fighting is dropped.</summary>
    [Test]
    public void Boundaries()
    {
        this.Attack(100, 5000, 16 * 60);
        Assert.That(this._watch.Drain(), Has.Count.EqualTo(1));

        this._clock.Now = this._clock.Now.AddMinutes(5);
        Assert.That(this._watch.Drain(), Has.Count.EqualTo(1));

        this.Attack(100, 5000, 60);
        this._player.Attributes![Stats.Resets] = 3;
        this.Attack(100, 5000, 60);
        var hunts = this.TakeHunts();
        Assert.That(hunts.Select(h => h.GetProperty("profile").GetProperty("reset").GetInt32()), Is.EqualTo(new[] { 0, 3 }));

        this.Attack(100, 5000, 20);
        Assert.That(this._watch.Drain(true), Is.Empty);
        Assert.That(this._watch.Errors, Is.Zero);
    }

    /// <summary>Bosses, monsters of other players and hits on a map which the player left don't count.</summary>
    [Test]
    public async Task OtherTargetsAsync()
    {
        var owner = await PlayerTestHelper.CreatePlayerAsync(this._player.GameContext).ConfigureAwait(false);
        var summoned = await this.CreateMonsterAsync(MonsterNumber, new SummonedMonsterIntelligence(owner)).ConfigureAwait(false);
        var boss = await this.CreateMonsterAsync(MonsterNumber + 1, new Mock<INpcIntelligence>().Object).ConfigureAwait(false);
        var bosses = new BossResetDamageConfiguration();
        bosses.Bosses.Add(new BossResetDamageBoss { MonsterNumber = MonsterNumber + 1, MapNumber = 0 });
        this._player.GameContext.FeaturePlugIns.AddPlugIn(new BossResetDamagePlugIn { Configuration = bosses }, true);
        var map = this._player.CurrentMap;
        for (var i = 0; i < 60; i++)
        {
            this._clock.Now = this._clock.Now.AddSeconds(1);
            this._player.CurrentMap = map;
            this._watch.Hit(this._player, summoned, new HitInfo(100, 0, default), null, 5000, false, false);
            this._watch.Hit(this._player, boss, new HitInfo(100, 0, default), null, 5000, false, false);
            this._player.CurrentMap = null;
            this._watch.Hit(this._player, this._monster, new HitInfo(100, 0, default), null, 5000, false, false);
        }

        Assert.That(this._watch.Drain(true), Is.Empty);
        Assert.That(this._watch.Errors, Is.Zero);
    }

    /// <summary>The real attack path reports what the monster lost, and costs little.</summary>
    [Test]
    [NonParallelizable]
    public async Task CombatPathAsync()
    {
        this._player.Attributes!.AddElement(new ConstantElement(1000), Stats.AttackRatePvm);
        this._player.Attributes.AddElement(new ConstantElement(1000), Stats.MinimumPhysBaseDmg);
        this._player.Attributes.AddElement(new ConstantElement(1200), Stats.MaximumPhysBaseDmg);
        var saved = PveWatcher.Current;
        try
        {
            foreach (var enabled in new[] { false, true })
            {
                PveWatcher.Current = enabled ? this._watch : null;
                this._monster.Health = 1_000_000_000;
                var samples = new double[5000];
                for (var i = 0; i < samples.Length; i++)
                {
                    this._clock.Now = this._clock.Now.AddMilliseconds(100);
                    var before = Stopwatch.GetTimestamp();
                    await this._monster.AttackByAsync(this._player, null, false).ConfigureAwait(false);
                    samples[i] = Stopwatch.GetElapsedTime(before).TotalMicroseconds;
                }

                Array.Sort(samples);
                TestContext.Out.WriteLine($"Watcher={enabled} median={samples[2500]}us p95={samples[4750]}us");
            }

            var prey = this.TakeHunts().Single().GetProperty("monsters").GetProperty("304");
            Assert.That(prey.GetProperty("hits").GetInt32() + prey.GetProperty("misses").GetInt32(), Is.EqualTo(5000));
            Assert.That(prey.GetProperty("dealt").GetDouble(), Is.EqualTo(1_000_000_000 - this._monster.Health));
            Assert.That(this._watch.Errors, Is.Zero);
        }
        finally
        {
            PveWatcher.Current = saved;
        }
    }

    private void Attack(uint damage, int health, int times = 1, bool killed = false)
    {
        for (var i = 0; i < times; i++)
        {
            this._clock.Now = this._clock.Now.AddSeconds(1);
            this._watch.Hit(this._player, this._monster, new HitInfo(damage, 0, default), null, health, killed, false);
        }
    }

    private List<JsonElement> TakeHunts()
        => this._watch.Drain(true).Select(x => JsonSerializer.SerializeToElement(x, JsonSerializerOptions.Web)).ToList();

    private async Task<Monster> CreateMonsterAsync(short number, INpcIntelligence intelligence)
    {
        var map = (await this._player.GameContext.GetMapAsync(0).ConfigureAwait(false))!;

        // A unique id, because the attributes of monster definitions are cached by their id.
        var definition = new BasicModel.MonsterDefinition { Id = Guid.NewGuid(), Number = number, Designation = "Witch Queen" };
        var spawnArea = new MonsterSpawnArea { MonsterDefinition = definition, GameMap = map.Definition, X1 = 100, Y1 = 110, X2 = 100, Y2 = 110, Quantity = 1, SpawnTrigger = SpawnTrigger.Automatic, MaximumHealthOverride = 1_000_000 };
        var monster = new Monster(spawnArea, definition, map, NullDropGenerator.Instance, intelligence, this._player.GameContext.PlugInManager, this._player.GameContext.PathFinderPool);
        monster.Initialize();
        return monster;
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => this.Now;
    }
}
