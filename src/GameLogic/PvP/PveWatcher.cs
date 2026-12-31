// <copyright file="PveWatcher.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using System.Threading;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// Optional process-local observer of the damage which players deal to ordinary monsters, so that a class
/// or a character which hits them too weakly can be found. Only detached summaries leave the game thread.
/// </summary>
/// <remarks>
/// One summary covers a hunt: up to 15 minutes of one character on one map, with the same resets, alone or in a party.
/// Bosses of the <see cref="BossResetDamagePlugIn"/> are left out, because they have their own rules and limits.
/// The critical section only updates counters, like the one of the <see cref="PvpWatcher"/>.
/// </remarks>
public sealed class PveWatcher
{
    /// <summary>The key of reflected damage in the skills of a hunt.</summary>
    private const int ReflectKey = -1;

    /// <summary>The key of the damage of summoned monsters and pets.</summary>
    private const int SummonKey = -2;

    /// <summary>The key of the damage of poison over time.</summary>
    private const int PoisonKey = -3;

    /// <summary>The number of the magic effect with which an elf raises the damage of a player.</summary>
    private const short GreaterDamageEffect = 1;

    /// <summary>A longer time between two attacks is no fighting, e.g. waiting until the monsters are back.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(3);

    /// <summary>A hunt is reported after this time, even if it goes on.</summary>
    private static readonly TimeSpan Length = TimeSpan.FromMinutes(15);

    /// <summary>A hunt ends after this time without a hit.</summary>
    private static readonly TimeSpan Idle = TimeSpan.FromMinutes(5);

    /// <summary>Hunts with less fighting say nothing and are dropped.</summary>
    private static readonly TimeSpan Shortest = TimeSpan.FromSeconds(30);

    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, Hunt> _active = new();
    private readonly TimeProvider _clock;
    private List<object> _completed = [];
    private long _errors;

    /// <summary>Initializes a new instance of the <see cref="PveWatcher"/> class.</summary>
    /// <param name="clock">Clock used for the boundaries of a hunt.</param>
    public PveWatcher(TimeProvider clock)
    {
        this._clock = clock;
    }

    /// <summary>Gets or sets the observer installed by the all-in-one host.</summary>
    public static PveWatcher? Current { get; set; }

    /// <summary>Gets the number of observations which failed with an exception.</summary>
    public long Errors => Interlocked.Read(ref this._errors);

    /// <summary>Ends the hunts which are over and takes all completed ones.</summary>
    /// <param name="all">Whether the running hunts end, too, because the server stops.</param>
    /// <returns>Summaries to serialize off the combat path.</returns>
    public IReadOnlyCollection<object> Drain(bool all = false)
    {
        lock (this._gate)
        {
            var now = this._clock.GetUtcNow();
            foreach (var hunt in this._active.Values)
            {
                if (all || IsOver(hunt, now))
                {
                    this.Close(hunt);
                }
            }

            if (this._completed.Count == 0)
            {
                return [];
            }

            var result = this._completed;
            this._completed = [];
            return result;
        }
    }

    /// <summary>Records one hit, or miss, on a monster.</summary>
    /// <param name="player">Player to whom the hit belongs.</param>
    /// <param name="monster">Monster which was hit.</param>
    /// <param name="hit">Damage of the hit, which may be more than the monster had left.</param>
    /// <param name="skill">Attack skill, if available.</param>
    /// <param name="health">Health of the monster before the hit.</param>
    /// <param name="killed">Whether the monster died.</param>
    /// <param name="summon">Whether a summoned monster or a pet of the player made the hit.</param>
    internal void Hit(Player player, Monster monster, HitInfo hit, Skill? skill, int health, bool killed, bool summon)
    {
        try
        {
            // Projectiles and poison which hit after the player left the map belong to no hunt.
            if (player.SelectedCharacter is not { } character
                || player.Attributes is not { } attributes
                || monster.SummonedBy is not null
                || !ReferenceEquals(player.CurrentMap, monster.CurrentMap)
                || BossResetDamagePlugIn.IsActiveBoss(player, monster))
            {
                return;
            }

            var key = hit.Attributes switch
            {
                _ when summon => SummonKey,
                var kind when (kind & DamageAttributes.Reflected) != 0 => ReflectKey,
                var kind when (kind & DamageAttributes.Poison) != 0 => PoisonKey,
                _ => skill?.Number ?? 0,
            };
            var now = this._clock.GetUtcNow();
            var resets = attributes[Stats.Resets];
            lock (this._gate)
            {
                if (this.Find(character.Id, player, resets, now) is { } running)
                {
                    Count(running, monster, hit, skill, key, health, killed, now);
                    return;
                }
            }

            if (key < 0)
            {
                // Only an own attack starts a hunt.
                return;
            }

            // The snapshot reads the inventory with its own locks, so it's taken outside of the gate.
            var opening = new Hunt(character.Id, character.Name, WatcherProfile.Take(player, null, null), player.CurrentMap, player, resets, now);
            lock (this._gate)
            {
                var hunt = this.Find(character.Id, player, resets, now);
                if (hunt is null)
                {
                    if (this._active.TryGetValue(character.Id, out var previous))
                    {
                        this.Close(previous);
                    }

                    this._active[character.Id] = hunt = opening;
                }

                Count(hunt, monster, hit, skill, key, health, killed, now);
            }
        }
        catch (Exception)
        {
            // Never fail gameplay or log character data on a telemetry failure.
            Interlocked.Increment(ref this._errors);
        }
    }

    private static bool IsOver(Hunt hunt, DateTimeOffset now) => now - hunt.Start >= Length || now - hunt.Last >= Idle;

    private static void Count(Hunt hunt, Monster monster, HitInfo hit, Skill? skill, int key, int health, bool killed, DateTimeOffset now)
    {
        // Without the bonus of a paid buff, which would make the class of its owner look stronger than it is.
        var damage = hit.OwnDamage ?? hit.TotalDamage;
        var dealt = Math.Min(damage, (uint)Math.Max(health, 0));
        if (!hunt.Skills.TryGetValue(key, out var totals))
        {
            totals = hunt.Skills[key] = new SkillTotals(key switch
            {
                ReflectKey => "Reflect",
                SummonKey => "Summon",
                PoisonKey => "Poison",
                _ => skill?.Name.ValueInNeutralLanguage,
            });
        }

        totals.Damage += damage;
        totals.Dealt += dealt;
        totals.Hits += damage > 0 ? 1 : 0;
        totals.Misses += damage == 0 ? 1 : 0;
        totals.Critical += (hit.Attributes & DamageAttributes.Critical) != 0 ? 1 : 0;
        totals.Excellent += (hit.Attributes & DamageAttributes.Excellent) != 0 ? 1 : 0;
        hunt.Last = now;
        if (key is ReflectKey or SummonKey)
        {
            // Neither tells how strong the attacks of the character are.
            return;
        }

        var number = monster.Definition.Number;
        if (!hunt.Monsters.TryGetValue(number, out var prey))
        {
            prey = hunt.Monsters[number] = new Prey(monster.Definition.Designation.ValueInNeutralLanguage, monster.Attributes[Stats.Level]);
        }

        prey.Dealt += dealt;
        prey.Kills += killed ? 1 : 0;
        if (key == PoisonKey)
        {
            return;
        }

        prey.Damage += damage;
        prey.Hits += damage > 0 ? 1 : 0;
        prey.Misses += damage == 0 ? 1 : 0;
        if (now - hunt.LastAttack is var gap && gap > TimeSpan.Zero)
        {
            hunt.Fighting += gap <= Pause ? gap : TimeSpan.Zero;
            hunt.LastAttack = now;
        }
    }

    private Hunt? Find(Guid character, Player player, float resets, DateTimeOffset now)
    {
        var isSame = this._active.TryGetValue(character, out var hunt)
            && ReferenceEquals(hunt.Map, player.CurrentMap)
            && hunt.InParty == (player.Party is not null)
            && hunt.Resets.Equals(resets)
            && !IsOver(hunt, now);
        return isSame ? hunt : null;
    }

    private void Close(Hunt hunt)
    {
        this._active.Remove(hunt.Character);
        if (hunt.Fighting >= Shortest)
        {
            this._completed.Add(new Summary(
                Guid.NewGuid(),
                hunt.Start,
                hunt.Last,
                hunt.Name,
                hunt.Map?.Definition.Number,
                hunt.InParty,
                hunt.InEvent,
                hunt.IsOffline,
                hunt.HasDamageBuff,
                hunt.Fighting.TotalSeconds,
                hunt.Profile,
                hunt.Monsters,
                hunt.Skills));
        }
    }

    private sealed record Summary(
        Guid Id,
        DateTimeOffset Start,
        DateTimeOffset End,
        string Name,
        short? Map,
        bool Party,
        bool Event,
        bool Offline,
        bool DamageBuff,
        double Seconds,
        WatcherProfile Profile,
        Dictionary<short, Prey> Monsters,
        Dictionary<int, SkillTotals> Skills);

    private sealed class Hunt(Guid character, string name, WatcherProfile profile, GameMap? map, Player player, float resets, DateTimeOffset start)
    {
        public Guid Character { get; } = character;

        public string Name { get; } = name;

        public WatcherProfile Profile { get; } = profile;

        public GameMap? Map { get; } = map;

        public bool InParty { get; } = player.Party is not null;

        public bool InEvent { get; } = player.CurrentMiniGame is not null;

        public bool IsOffline { get; } = player is OfflinePlayer;

        public bool HasDamageBuff { get; } = profile.EffectIds.Contains(GreaterDamageEffect);

        public float Resets { get; } = resets;

        public DateTimeOffset Start { get; } = start;

        public DateTimeOffset Last { get; set; } = start;

        public DateTimeOffset LastAttack { get; set; } = start;

        public TimeSpan Fighting { get; set; }

        public Dictionary<short, Prey> Monsters { get; } = new();

        public Dictionary<int, SkillTotals> Skills { get; } = new();
    }

    private sealed class Prey(string name, float level)
    {
        public string Name { get; } = name;

        public float Level { get; } = level;

        public int Hits { get; set; }

        public int Misses { get; set; }

        /// <summary>Gets or sets the full damage of the hits, also what the monster didn't have left.</summary>
        public double Damage { get; set; }

        /// <summary>Gets or sets the health which the monsters lost, by poison, too.</summary>
        public double Dealt { get; set; }

        public int Kills { get; set; }
    }

    private sealed class SkillTotals(string? name)
    {
        public string? Name { get; } = name;

        public int Hits { get; set; }

        public int Misses { get; set; }

        public int Critical { get; set; }

        public int Excellent { get; set; }

        public double Damage { get; set; }

        public double Dealt { get; set; }
    }
}
