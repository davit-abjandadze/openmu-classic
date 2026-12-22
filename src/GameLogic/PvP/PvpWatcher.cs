// <copyright file="PvpWatcher.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Channels;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Optional process-local combat observer. Only detached summaries leave the game thread.
/// </summary>
/// <remarks>
/// The critical section only updates counters; player snapshots, which read the inventory and
/// the effect list with their own locks, are taken before entering it. So waiting for the gate
/// costs microseconds and no event is dropped because another thread is recording at the same time.
/// </remarks>
public sealed class PvpWatcher
{
    private const string OpenMode = "open";

    /// <summary>Open fights end after this time without a hostile action.</summary>
    private static readonly TimeSpan OpenIdle = TimeSpan.FromSeconds(15);

    /// <summary>Official matches which never reported their end are closed after this time.</summary>
    private static readonly TimeSpan MatchIdle = TimeSpan.FromHours(1);

    /// <summary>Projectiles which land after a decided fight must not start a new one.</summary>
    private static readonly TimeSpan AfterEnd = TimeSpan.FromSeconds(2);

    /// <summary>Longest time an effect given by another player is remembered.</summary>
    private static readonly TimeSpan BuffMemory = TimeSpan.FromHours(1);

    private static readonly ConditionalWeakTable<PvpClassBalanceConfiguration, string> Versions = new();

    private readonly Lock _gate = new();
    private readonly Dictionary<(Guid, Guid), Fight> _active = new();
    private readonly Dictionary<(Guid, Guid), DateTimeOffset> _ended = new();
    private readonly Dictionary<(Guid Character, short Effect), DateTimeOffset> _externalBuffs = new();
    private readonly Channel<object> _completed = Channel.CreateBounded<object>(256);
    private readonly TimeProvider _clock;
    private long _errors;
    private long _discarded;

    /// <summary>Initializes a new instance of the <see cref="PvpWatcher"/> class.</summary>
    /// <param name="clock">Clock used for fight boundaries.</param>
    public PvpWatcher(TimeProvider clock)
    {
        this._clock = clock;
    }

    private enum HitResult
    {
        Ignored,
        Recorded,
        NeedsOpening,
    }

    /// <summary>Gets or sets the observer installed by the all-in-one host.</summary>
    public static PvpWatcher? Current { get; set; }

    /// <summary>Gets the number of observations which failed with an exception.</summary>
    public long Errors => Interlocked.Read(ref this._errors);

    /// <summary>Gets the number of completed fights discarded because the staging channel was full.</summary>
    public long Discarded => Interlocked.Read(ref this._discarded);

    /// <summary>Expires idle fights and drains immutable results from the bounded staging channel.</summary>
    /// <returns>Summaries to serialize off the combat path.</returns>
    public IEnumerable<object> Drain()
    {
        this.Observe(() =>
        {
            this.Expire(this._clock.GetUtcNow());
            return true;
        });

        while (this._completed.Reader.TryRead(out var summary))
        {
            yield return summary;
        }
    }

    /// <summary>Records one result for the whole duel, including all of its rounds.</summary>
    /// <param name="room">Official match.</param>
    /// <param name="start">Whether the match is starting.</param>
    internal void Duel(DuelRoom room, bool start)
    {
        var a = room.Requester;
        var b = room.Opponent;
        if (start)
        {
            if (this.Capture(a, b, null, null) is not { } opening)
            {
                return;
            }

            this.Observe(() =>
            {
                var now = this._clock.GetUtcNow();
                if (this._active.TryGetValue(Key(a, b), out var previous))
                {
                    this.Close(previous, "transition");
                }

                this.Open(a, b, opening, room.ReportResultAsync is null ? "duel" : "olympiad", now);
                return true;
            });

            return;
        }

        this.Observe(() =>
        {
            if (!this._active.TryGetValue(Key(a, b), out var fight) || fight.Mode == OpenMode)
            {
                return false;
            }

            fight.Last = this._clock.GetUtcNow();
            if (room.State == DuelState.DuelFinished)
            {
                if (room.ScoreRequester == room.ScoreOpponent)
                {
                    this.Close(fight, "draw");
                }
                else
                {
                    this.Close(fight, "score", room.ScoreRequester > room.ScoreOpponent ? 0 : 1);
                }
            }
            else if (room.Forfeited is { } leaver)
            {
                // Side 0 is always the requester, see Open.
                this.Close(fight, "forfeit", leaver == a ? 1 : 0);
            }
            else
            {
                this.Close(fight, "cancelled");
            }

            return true;
        });
    }

    /// <summary>Captures actual damage using the resources available before the hit.</summary>
    /// <param name="source">Attacker.</param>
    /// <param name="target">Defender.</param>
    /// <param name="hit">Damage before resource caps.</param>
    /// <param name="skill">Attack skill, if available.</param>
    /// <param name="hp">Initial health.</param>
    /// <param name="sd">Initial shield.</param>
    /// <param name="killed">Whether the target died.</param>
    internal void Hit(Player source, Player target, HitInfo hit, Skill? skill, float hp, float sd, bool killed)
    {
        // Projectiles of a dead attacker and hits on a dead target belong to no fight.
        if (!source.IsAlive || source.Attributes is not { } attributes || attributes[Stats.CurrentHealth] < 1 || hp < 1)
        {
            return;
        }

        var now = this._clock.GetUtcNow();
        if (this.Observe(() => this.Record(source, target, hit, skill, sd, hp, killed, now, null)) != HitResult.NeedsOpening)
        {
            return;
        }

        // The snapshot is taken outside the gate; Record checks again whether another thread opened the fight meanwhile.
        if (this.Capture(source, target, hp, sd) is { } opening)
        {
            this.Observe(() => this.Record(source, target, hit, skill, sd, hp, killed, now, opening));
        }
    }

    /// <summary>Ends open fights on a map transition or disconnect.</summary>
    /// <param name="player">Departing participant.</param>
    /// <param name="reason">End reason.</param>
    internal void Leave(Player player, string reason) => this.Observe(() =>
    {
        this.LeaveCore(player, reason);
        return true;
    });

    /// <summary>Remembers who gave an effect, so that only effects of other players mark a fight as assisted.</summary>
    /// <param name="recipient">Player who received the effect.</param>
    /// <param name="effect">Number of the magic effect.</param>
    /// <param name="external">Whether another player gave it.</param>
    internal void Buff(Player recipient, short effect, bool external) => this.Observe(() =>
    {
        if (recipient.SelectedCharacter?.Id is not { } id)
        {
            return false;
        }

        if (!external)
        {
            this._externalBuffs.Remove((id, effect));
            return true;
        }

        this._externalBuffs[(id, effect)] = this._clock.GetUtcNow();
        foreach (var fight in this._active.Values)
        {
            fight.Assisted |= fight.First == id || fight.Second == id;
        }

        return true;
    });

    /// <summary>Records actual healing after resource caps.</summary>
    /// <param name="player">Recipient.</param>
    /// <param name="amount">Actual recovery.</param>
    /// <param name="shield">Whether the shield was restored.</param>
    /// <param name="potion">Whether recovery came from a potion.</param>
    /// <param name="external">Whether another player helped.</param>
    internal void Recover(Player player, float amount, bool shield, bool potion, bool external) => this.Observe(() =>
    {
        var id = player.SelectedCharacter?.Id;
        foreach (var fight in this._active.Values)
        {
            if (fight.First != id && fight.Second != id)
            {
                continue;
            }

            var side = fight.Sides[fight.First == id ? 0 : 1];
            fight.Assisted |= external;
            side.RestoredHp += shield ? 0 : Math.Max(amount, 0);
            side.RestoredSd += shield ? Math.Max(amount, 0) : 0;
            side.Potion += potion ? Math.Max(amount, 0) : 0;
        }

        return true;
    });

    /// <summary>Records the end of a combo attempt, or a skill outside of one.</summary>
    /// <remarks>
    /// The skill is registered before it hits. The result counts when the player hits (or misses) the opponent
    /// the next time, so combos on monsters after the last exchange of an open fight stay out of it.
    /// </remarks>
    /// <param name="player">Player who performed the skills.</param>
    /// <param name="result">How the attempt ended.</param>
    /// <param name="skillCount">Number of performed skills which belong to the result.</param>
    internal void Combo(Player player, ComboResult result, int skillCount) => this.Observe(() =>
    {
        var id = player.SelectedCharacter?.Id;
        foreach (var fight in this._active.Values)
        {
            if (fight.First != id && fight.Second != id)
            {
                continue;
            }

            var side = fight.Sides[fight.First == id ? 0 : 1];
            var ofLastRound = side.NewRound && result == ComboResult.TooLate;
            side.NewRound = false;
            if (!ofLastRound)
            {
                (side.PendingCombo ??= new ComboTotals()).Count(result, skillCount);
            }
        }

        return true;
    });

    private static (Guid Low, Guid High) Key(Player a, Player b)
    {
        var x = a.SelectedCharacter!.Id;
        var y = b.SelectedCharacter!.Id;
        return x.CompareTo(y) < 0 ? (x, y) : (y, x);
    }

    private static Profile Snapshot(Player player, float? hp, float? sd)
    {
        var attr = player.Attributes!;
        var character = player.SelectedCharacter!;
        return new Profile
        {
            Character = character.Id,
            Id = Convert.ToHexString(SHA256.HashData(character.Id.ToByteArray()))[..24],
            Line = character.CharacterClass!.Number & ~3,
            Bot = player.Account?.IsBot == true || player.IsTemplatePlayer,
            Level = attr[Stats.Level],
            Reset = attr[Stats.Resets],
            Build = [attr[Stats.TotalStrength], attr[Stats.TotalAgility], attr[Stats.TotalVitality], attr[Stats.TotalEnergy], attr[Stats.TotalLeadership]],
            Hp = hp ?? attr[Stats.CurrentHealth],
            Sd = sd ?? attr[Stats.CurrentShield],
            MaxHp = attr[Stats.MaximumHealth],
            MaxSd = attr[Stats.MaximumShield],
            Defense = attr[Stats.DefensePvp],
            Speed = attr[Stats.AttackSpeedAny],
            CanCombo = attr[Stats.IsSkillComboAvailable] > 0,
            EffectIds = player.MagicEffectList.GetActiveEffectsSnapshot().Select(e => e.Id).ToArray(),
            Gear = player.Inventory?.Items.Where(i => i.ItemSlot <= InventoryConstants.LastEquippableItemSlotIndex).Select(i => new GearItem(
                i.ItemSlot,
                i.Definition?.Group,
                i.Definition?.Number,
                i.Level,
                i.ItemOptions.Where(o => o.ItemOption?.OptionType == ItemOptionTypes.Excellent).Select(o => o.ItemOption!.Number).ToArray(),
                i.ItemSetGroups.Any(g => g.AncientSetDiscriminator != 0))).ToArray() ?? [],
        };
    }

    private (Profile A, Profile B)? Capture(Player a, Player b, float? hp, float? sd)
    {
        try
        {
            return (Snapshot(a, null, null), Snapshot(b, hp, sd));
        }
        catch (Exception)
        {
            // Never fail gameplay or log character data on a telemetry failure.
            Interlocked.Increment(ref this._errors);
            return null;
        }
    }

    private T? Observe<T>(Func<T> action)
    {
        try
        {
            lock (this._gate)
            {
                return action();
            }
        }
        catch (Exception)
        {
            // Never fail gameplay or log character data on a telemetry failure.
            Interlocked.Increment(ref this._errors);
            return default;
        }
    }

    private HitResult Record(Player source, Player target, HitInfo hit, Skill? skill, float sd, float hp, bool killed, DateTimeOffset now, (Profile A, Profile B)? opening)
    {
        var key = Key(source, target);
        if (key.Low == key.High || (this._ended.TryGetValue(key, out var ended) && now - ended < AfterEnd))
        {
            return HitResult.Ignored;
        }

        this._active.TryGetValue(key, out var fight);
        if (fight is null && source.DuelRoom is { State: DuelState.DuelStarted } room && room.IsDuelist(source) && room.IsDuelist(target))
        {
            // A missing opening snapshot must not turn an official round into an open-world kill.
            return HitResult.Ignored;
        }

        if (fight is null || (fight.Mode == OpenMode && now - fight.Last >= OpenIdle))
        {
            if (opening is not { } profiles)
            {
                return HitResult.NeedsOpening;
            }

            this.Expire(now);
            fight = this.Open(source, target, profiles, OpenMode, now);
        }

        try
        {
            this.Accumulate(fight, source, target, hit, skill, sd, hp, killed, now);
        }
        catch (Exception)
        {
            fight.Partial = true;
            throw;
        }

        return HitResult.Recorded;
    }

    private void Accumulate(Fight fight, Player source, Player target, HitInfo hit, Skill? skill, float sd, float hp, bool killed, DateTimeOffset now)
    {
        fight.Last = now;
        fight.Mixed |= !ReferenceEquals(fight.Configuration, source.GameContext.FeaturePlugIns.GetPlugIn<PvpClassBalancePlugIn>()?.Configuration);
        var index = source.SelectedCharacter!.Id == fight.First ? 0 : 1;
        var side = fight.Sides[index];
        var reflected = (hit.Attributes & DamageAttributes.Reflected) != 0;
        var number = reflected ? -1 : skill?.Number ?? 0;
        if (!side.Skills.TryGetValue(number, out var stats))
        {
            stats = side.Skills[number] = new SkillTotals(reflected ? "Reflect" : skill?.Name.ValueInNeutralLanguage);
        }

        var shield = Math.Clamp(sd, 0, hit.ShieldDamage);
        var health = Math.Clamp(hp, 0, hit.HealthDamage + (hit.ShieldDamage - shield));
        stats.Hp += health;
        stats.Sd += shield;
        stats.Hits += hit.TotalDamage > 0 ? 1 : 0;
        stats.Misses += hit.TotalDamage == 0 ? 1 : 0;
        stats.Critical += (hit.Attributes & DamageAttributes.Critical) != 0 ? 1 : 0;
        stats.Excellent += (hit.Attributes & DamageAttributes.Excellent) != 0 ? 1 : 0;
        if (!reflected && side.PendingCombo is { } combo)
        {
            (side.Combo ??= new ComboTotals()).Add(combo);
            side.PendingCombo = null;
        }

        if (now - fight.Start <= TimeSpan.FromSeconds(2))
        {
            side.Burst += health + shield;
        }

        if (killed)
        {
            fight.Rounds.Add(new Round(now, index));
            foreach (var each in fight.Sides)
            {
                // A combo which the kill cut off is not a failed one of the next round.
                each.NewRound = true;
            }

            if (fight.Mode == OpenMode)
            {
                this.Close(fight, "kill", index);
            }

            this.LeaveCore(target, "interrupted");
        }
    }

    private Fight Open(Player a, Player b, (Profile A, Profile B) profiles, string mode, DateTimeOffset now)
    {
        if (this._active.Count >= 2048)
        {
            this.Close(this._active.Values.MinBy(f => f.Last)!, "capacity");
        }

        this.MarkExternalEffects(profiles.A, now);
        this.MarkExternalEffects(profiles.B, now);
        var fight = new Fight(
            a.SelectedCharacter!.Id,
            b.SelectedCharacter!.Id,
            mode,
            now,
            [new Side(profiles.A), new Side(profiles.B)],
            (a.GameContext as IGameServerContext)?.Id ?? 0,
            a.CurrentMap?.Definition.Number,
            a.GameContext.FeaturePlugIns.GetPlugIn<PvpClassBalancePlugIn>()?.Configuration);
        foreach (var other in this._active.Values)
        {
            if (other.First == fight.First || other.First == fight.Second || other.Second == fight.First || other.Second == fight.Second)
            {
                other.Group = fight.Group = true;
            }
        }

        this._active.Add(Key(a, b), fight);
        return fight;
    }

    private void MarkExternalEffects(Profile profile, DateTimeOffset now)
    {
        profile.Buffs = profile.EffectIds
            .Select(id => new BuffInfo(id, this._externalBuffs.TryGetValue((profile.Character, id), out var given) && now - given < BuffMemory))
            .ToArray();
    }

    private void Expire(DateTimeOffset now)
    {
        foreach (var fight in this._active.Values)
        {
            if (now - fight.Last >= (fight.Mode == OpenMode ? OpenIdle : MatchIdle))
            {
                this.Close(fight, "idle");
            }
        }

        foreach (var (key, ended) in this._ended)
        {
            if (now - ended >= AfterEnd)
            {
                this._ended.Remove(key);
            }
        }

        foreach (var (key, given) in this._externalBuffs)
        {
            if (now - given >= BuffMemory)
            {
                this._externalBuffs.Remove(key);
            }
        }
    }

    private void LeaveCore(Player player, string reason)
    {
        var id = player.SelectedCharacter?.Id;
        foreach (var fight in this._active.Values)
        {
            if (fight.Mode == OpenMode && (fight.First == id || fight.Second == id))
            {
                this.Close(fight, reason);
            }
        }
    }

    private void Close(Fight fight, string reason, int? winner = null)
    {
        var key = fight.First.CompareTo(fight.Second) < 0 ? (fight.First, fight.Second) : (fight.Second, fight.First);
        this._active.Remove(key);
        if (reason is not ("idle" or "capacity" or "transition"))
        {
            // A transition continues with an official match and an idle pair may fight again right away.
            this._ended[key] = fight.Last;
        }

        if (!this._completed.Writer.TryWrite(new Summary(
                Guid.NewGuid(),
                fight.Start,
                fight.Last,
                fight.Mode,
                fight.Map,
                fight.Server,
                fight.Group,
                fight.Assisted,
                fight.Partial,
                fight.Sides,
                fight.Rounds,
                fight.Version,
                fight.Mixed,
                reason,
                winner)))
        {
            Interlocked.Increment(ref this._discarded);
        }
    }

    private sealed record Summary(
        Guid Id,
        DateTimeOffset Start,
        DateTimeOffset End,
        string Mode,
        int? Map,
        int Server,
        bool Group,
        bool Assisted,
        bool Partial,
        Side[] Sides,
        List<Round> Rounds,
        string Version,
        bool Mixed,
        string Reason,
        int? Winner);

    private sealed record Round(DateTimeOffset At, int Winner);

    private sealed record GearItem(byte Slot, byte? Group, short? Number, byte Level, int[] Excellent, bool Ancient);

    private sealed record BuffInfo(short Id, bool External);

    private sealed record Fight(Guid First, Guid Second, string Mode, DateTimeOffset Start, Side[] Sides, int Server, int? Map, PvpClassBalanceConfiguration? Configuration)
    {
        public DateTimeOffset Last { get; set; } = Start;

        public bool Group { get; set; }

        public bool Assisted { get; set; }

        public bool Partial { get; set; }

        public List<Round> Rounds { get; } = [];

        public bool Mixed { get; set; }

        public string Version { get; } = typeof(PvpWatcher).Module.ModuleVersionId.ToString("N")[..12] + "-" +
            (Configuration is null ? "off" : Versions.GetValue(Configuration, static config => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(config)))[..16]));
    }

    private sealed record Side(Profile Profile)
    {
        public Dictionary<int, SkillTotals> Skills { get; } = new();

        public double Burst { get; set; }

        public double RestoredHp { get; set; }

        public double RestoredSd { get; set; }

        public double Potion { get; set; }

        /// <summary>Gets or sets the combo results, or null if the player performed no combo skill.</summary>
        public ComboTotals? Combo { get; set; }

        [JsonIgnore]
        public ComboTotals? PendingCombo { get; set; }

        [JsonIgnore]
        public bool NewRound { get; set; }
    }

    private sealed class Profile
    {
        [JsonIgnore]
        public Guid Character { get; init; }

        [JsonIgnore]
        public short[] EffectIds { get; init; } = [];

        public string Id { get; init; } = string.Empty;

        public int Line { get; init; }

        public bool Bot { get; init; }

        public float Level { get; init; }

        public float Reset { get; init; }

        public float[] Build { get; init; } = [];

        public float Hp { get; init; }

        public float Sd { get; init; }

        public float MaxHp { get; init; }

        public float MaxSd { get; init; }

        public float Defense { get; init; }

        public float Speed { get; init; }

        public bool CanCombo { get; init; }

        public BuffInfo[] Buffs { get; set; } = [];

        public GearItem[] Gear { get; init; } = [];
    }

    private sealed class ComboTotals
    {
        public int Completed { get; set; }

        public int WrongSkill { get; set; }

        public int Restarted { get; set; }

        public int TooLate { get; set; }

        /// <summary>Gets or sets the number of skills which were part of completed combos.</summary>
        public int ComboSkills { get; set; }

        /// <summary>Gets or sets the number of skills which were part of failed attempts or of none.</summary>
        public int OtherSkills { get; set; }

        public void Count(ComboResult result, int skillCount)
        {
            this.Completed += result == ComboResult.Completed ? 1 : 0;
            this.WrongSkill += result == ComboResult.WrongSkill ? 1 : 0;
            this.Restarted += result == ComboResult.Restarted ? 1 : 0;
            this.TooLate += result == ComboResult.TooLate ? 1 : 0;
            this.ComboSkills += result == ComboResult.Completed ? skillCount : 0;
            this.OtherSkills += result == ComboResult.Completed ? 0 : skillCount;
        }

        public void Add(ComboTotals other)
        {
            this.Completed += other.Completed;
            this.WrongSkill += other.WrongSkill;
            this.Restarted += other.Restarted;
            this.TooLate += other.TooLate;
            this.ComboSkills += other.ComboSkills;
            this.OtherSkills += other.OtherSkills;
        }
    }

    private sealed class SkillTotals(string? name)
    {
        public string? Name { get; } = name;

        public double Hp { get; set; }

        public double Sd { get; set; }

        public int Hits { get; set; }

        public int Misses { get; set; }

        public int Critical { get; set; }

        public int Excellent { get; set; }
    }
}
