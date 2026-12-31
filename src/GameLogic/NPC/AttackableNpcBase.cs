// <copyright file="AttackableNpcBase.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.NPC;

using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// An abstract base class for an <see cref="IAttackable"/> <see cref="NonPlayerCharacter"/>.
/// </summary>
public abstract class AttackableNpcBase : NonPlayerCharacter, IAttackable
{
    private const byte MaximumDropDistance = 2;
    private const short IceSkillNumber = 7;

    private readonly IEventStateProvider? _eventStateProvider;
    private readonly IDropGenerator _dropGenerator;
    private readonly PlugInManager _plugInManager;

    private int _health;
    private int _isRemoved;

    /// <summary>
    /// Initializes a new instance of the <see cref="AttackableNpcBase" /> class.
    /// </summary>
    /// <param name="spawnInfo">The spawn information.</param>
    /// <param name="stats">The stats.</param>
    /// <param name="map">The map.</param>
    /// <param name="eventStateProvider">The event state provider.</param>
    /// <param name="dropGenerator">The drop generator.</param>
    /// <param name="plugInManager">The plug in manager.</param>
    protected AttackableNpcBase(MonsterSpawnArea spawnInfo, MonsterDefinition stats, GameMap map, IEventStateProvider? eventStateProvider, IDropGenerator dropGenerator, PlugInManager plugInManager)
        : base(spawnInfo, stats, map)
    {
        this._eventStateProvider = eventStateProvider;
        this._dropGenerator = dropGenerator;
        this._plugInManager = plugInManager;
        this.MagicEffectList = new MagicEffectsList(this);
        this.Attributes = new MonsterAttributeHolder(this);
    }

    /// <summary>
    /// Occurs when this instance died.
    /// </summary>
    public event EventHandler<DeathInformation>? Died;

    /// <inheritdoc />
    public IAttributeSystem Attributes { get; }

    /// <inheritdoc />
    public MagicEffectsList MagicEffectList { get; }

    /// <inheritdoc />
    public bool IsAlive { get; private set; }

    /// <summary>
    /// Gets a value indicating whether this <see cref="IAttackable" /> is currently teleporting and can't be directly targeted.
    /// It can still receive damage, if the teleport target coordinates are within an target skill area for area attacks.
    /// </summary>
    /// <value>
    ///   <c>true</c> if teleporting; otherwise, <c>false</c>.
    /// </value>
    /// <remarks>Teleporting for monsters or npcs is not implemented yet.</remarks>
    public bool IsTeleporting => false;

    /// <inheritdoc />
    public DeathInformation? LastDeath { get; protected set; }

    /// <inheritdoc/>
    public override Point Position
    {
        get
        {
            return base.Position;
        }
        set
        {
            if (base.Position != value)
            {
                base.Position = value;
                this._plugInManager?.GetPlugInPoint<IAttackableMovedPlugIn>()?.AttackableMoved(this);
            }
        }
    }

    /// <summary>
    /// Gets or sets the current health.
    /// </summary>
    public int Health
    {
        get => Math.Max(Volatile.Read(ref this._health), 0);
        set => Interlocked.Exchange(ref this._health, value);
    }

    private bool ShouldRespawn => this.SpawnArea.SpawnTrigger == SpawnTrigger.Automatic
                                  || (this.SpawnArea.SpawnTrigger == SpawnTrigger.AutomaticDuringEvent && (this._eventStateProvider?.IsEventRunning ?? false))
                                  || (this.SpawnArea.SpawnTrigger == SpawnTrigger.AutomaticDuringWave && (this._eventStateProvider?.IsSpawnWaveActive(this.SpawnArea.WaveNumber) ?? false));

    /// <summary>
    /// Gets the delay after which this instance respawns. An event may have its own delay for the monsters which respawn during it.
    /// </summary>
    private TimeSpan RespawnDelay => this.SpawnArea.SpawnTrigger is SpawnTrigger.AutomaticDuringEvent or SpawnTrigger.AutomaticDuringWave
        ? this._eventStateProvider?.MonsterRespawnDelay ?? this.Definition.RespawnDelay
        : this.Definition.RespawnDelay;

    /// <inheritdoc />
    public async ValueTask<HitInfo?> AttackByAsync(IAttacker attacker, SkillEntry? skill, bool isCombo, double damageFactor = 1.0, bool? isFinalStreakHit = null)
    {
        if (this.Definition.ObjectKind == NpcObjectKind.Guard
            || this.IsAttackBlockedBySafezone(attacker)
            || !this.CanBeAttackedBy(attacker))
        {
            return null;
        }

        if (attacker is Player player_
            && Rand.NextRandomBool(attacker.Attributes[Stats.CrystalSwordIceChance])
            && player_.GameContext.Configuration.Skills.FirstOrDefault(s => s.Number == IceSkillNumber) is { } ice)
        {
            skill = new SkillEntry { Skill = ice };
        }

        var hitInfo = await attacker.CalculateDamageAsync(this, skill, isCombo, damageFactor).ConfigureAwait(false);

        if (skill?.Skill is not { } attackSkill || attackSkill.DamageType != DamageType.Fenrir)
        {
            attacker.ApplyAmmunitionConsumption(hitInfo);
        }

        await this.HitAsync(hitInfo, attacker, skill?.Skill, isFinalStreakHit).ConfigureAwait(false);

        if (hitInfo.HealthDamage > 0)
        {
            if (this.Attributes[Stats.IsFrozen] > 0)
            {
                await this.MagicEffectList.ShortenEffectsProducingSpecificStatAsync(Stats.IsFrozen, 1).ConfigureAwait(false);
            }

            if (this.Attributes[Stats.IsAsleep] > 0)
            {
                await this.MagicEffectList.ClearAllEffectsProducingSpecificStatAsync(Stats.IsAsleep).ConfigureAwait(false);
            }

            if (attacker is Player player)
            {
                await player.AfterHitTargetAsync(this.Attributes[Stats.DefensePvm], skill?.Skill?.DamageType).ConfigureAwait(false);

                if (this.IsAlive && Rand.NextRandomBool(player.Attributes![Stats.MaceMasteryStunChance]))
                {
                    await player.ApplyMaceMasteryStunEffectAsync(this).ConfigureAwait(false);
                }
            }

            if (attacker as IPlayerSurrogate is { } playerSurrogate)
            {
                await playerSurrogate.Owner.DecreaseRavenDurabilityAfterHitAsync(hitInfo.TotalDamage).ConfigureAwait(false);
            }
        }

        return hitInfo;
    }

    /// <inheritdoc />
    public abstract ValueTask ReflectDamageAsync(IAttacker reflector, uint damage);

    /// <inheritdoc />
    public abstract ValueTask ApplyPoisonDamageAsync(IAttacker initialAttacker, uint damage);

    /// <inheritdoc />
    public abstract ValueTask ApplyBleedingDamageAsync(IAttacker initialAttacker, uint damage);

    /// <inheritdoc/>
    public ValueTask KillInstantlyAsync()
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        this.Health = this.SpawnArea.MaximumHealthOverride ?? (int)this.Attributes[Stats.MaximumHealth];
        this.IsAlive = true;
    }

    /// <summary>
    /// Reloads the attributes from the <see cref="NonPlayerCharacter.Definition"/>, so that changes
    /// to the monster definition take effect on this already spawned instance.
    /// </summary>
    public void ReloadAttributes()
    {
        (this.Attributes as MonsterAttributeHolder)?.ApplyChanges();
    }

    /// <summary>
    /// Sets this initialized instance to the state of a killed one, without a killer and rewards,
    /// e.g. for a boss which was killed before the restart of the server.
    /// </summary>
    internal void SetKilled()
    {
        this.IsAlive = false;
        this.Health = 0;
    }

    /// <summary>
    /// Respawns this killed instance after the specified delay.
    /// </summary>
    /// <param name="delay">The delay.</param>
    internal void RespawnAfter(TimeSpan delay)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delay).ConfigureAwait(false);
                await this.RespawnAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.Fail($"Unexpected error during respawning the attackable npc {this}: {ex}", ex.StackTrace);
            }
        });
    }

    /// <summary>
    /// Removes this instance from the map for good.
    /// </summary>
    /// <remarks>
    /// It's done only once: a monster can be killed in the moment in which its wave ends, and its
    /// identifier may already belong to another object of the map when it would be removed again.
    /// </remarks>
    internal async ValueTask RemoveFromMapAndDisposeAsync()
    {
        if (Interlocked.Exchange(ref this._isRemoved, 1) == 1)
        {
            return;
        }

        await this.CurrentMap.RemoveAsync(this).ConfigureAwait(false);
        this.Dispose();
        this.OnRemoveFromMap();
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this.Died = null;
            this.IsAlive = false;
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Called when the object is removed from the map.
    /// </summary>
    protected virtual void OnRemoveFromMap()
    {
        // can be overwritten to do additional stuff.
    }

    /// <summary>
    /// Hits this instance with the specified hit information.
    /// </summary>
    /// <param name="hitInfo">The hit information.</param>
    /// <param name="attacker">The attacker.</param>
    /// <param name="skill">The skill.</param>
    /// <param name="isFinalStreakHit">
    ///     Not <c>null</c> when it's a rage fighter multiple hit skill:
    ///     <c>true</c>, if it's the final hit;
    ///     <c>false</c>, for other hits.
    /// </param>
    protected async ValueTask HitAsync(HitInfo hitInfo, IAttacker attacker, Skill? skill, bool? isFinalStreakHit = null)
    {
        if (!this.IsAlive)
        {
            return;
        }

        var health = this.Health;
        var killed = this.TryHit(hitInfo.TotalDamage, hitInfo.OwnDamage ?? hitInfo.TotalDamage, attacker);

        var player = this.GetHitNotificationTarget(attacker);
        if (player is not null)
        {
            if (this is Monster monster)
            {
                PvP.PveWatcher.Current?.Hit(player, monster, hitInfo, skill, health, killed, attacker != player);
            }

            if (isFinalStreakHit.HasValue)
            {
                hitInfo.Attributes |= DamageAttributes.RageFighterStreakHit;

                if (isFinalStreakHit.Value || killed)
                {
                    hitInfo.Attributes |= DamageAttributes.RageFighterStreakFinalHit;
                }
            }

            await player.InvokeViewPlugInAsync<IShowHitPlugIn>(p => p.ShowHitAsync(this, hitInfo)).ConfigureAwait(false);
            player.GameContext.PlugInManager.GetPlugInPoint<IAttackableGotHitPlugIn>()?.AttackableGotHit(this, attacker, hitInfo);
            player.GameContext.PlugInManager.GetPlugInPoint<IAttackableGotHitWithSkillPlugIn>()?.AttackableGotHit(this, attacker, hitInfo, skill);
        }

        if (killed)
        {
            this.LastDeath = new DeathInformation(attacker.Id, attacker.GetName(), hitInfo, skill?.Number ?? 0);
            await this.OnDeathAsync(attacker).ConfigureAwait(false);
            this.Died?.Invoke(this, this.LastDeath);
            if (!this.ShouldRespawn)
            {
                await this.RemoveFromMapAndDisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Gets the target of a hit notification.
    /// </summary>
    /// <param name="attacker">The attacker.</param>
    /// <returns>The target player of a hit notification.</returns>
    protected virtual Player? GetHitNotificationTarget(IAttacker attacker)
    {
        return attacker as Player ?? (attacker as IPlayerSurrogate)?.Owner;
    }

    /// <summary>
    /// Determines whether the specified attacker may attack this NPC.
    /// </summary>
    /// <param name="attacker">The attacker.</param>
    /// <returns><see langword="true"/> when the attack is allowed; otherwise, <see langword="false"/>.</returns>
    protected virtual bool CanBeAttackedBy(IAttacker attacker) => true;

    /// <summary>
    /// Registers the hit.
    /// </summary>
    /// <param name="attacker">The attacker.</param>
    protected virtual void RegisterHit(IAttacker attacker)
    {
        // can be overwritten
    }

    /// <summary>
    /// Called when an attacker takes health of this instance.
    /// </summary>
    /// <param name="attacker">The attacker.</param>
    /// <param name="ownDamage">The health which the attacker takes without a paid bonus (see <see cref="HitInfo.OwnDamage"/>), at most the remaining one.</param>
    protected virtual void OnHealthTaken(IAttacker attacker, uint ownDamage)
    {
        // can be overwritten
    }

    /// <summary>
    /// Gets the player who, together with the own party, owns the items which this killed instance drops.
    /// </summary>
    /// <param name="killer">The player who made the last hit.</param>
    /// <returns>The owner of the drop.</returns>
    protected virtual Player GetDropOwner(Player killer) => killer;

    /// <summary>
    /// Atomically restores health without exceeding the specified maximum.
    /// </summary>
    /// <param name="amount">The maximum amount of health to restore.</param>
    /// <param name="maximumHealth">The maximum health after the restoration.</param>
    /// <returns>The restored health.</returns>
    protected int RestoreHealth(int amount, int maximumHealth)
    {
        if (amount <= 0 || maximumHealth <= 0)
        {
            return 0;
        }

        while (true)
        {
            var currentHealth = Volatile.Read(ref this._health);
            if (currentHealth <= 0 || currentHealth >= maximumHealth)
            {
                return 0;
            }

            var restoredHealth = Math.Min(amount, maximumHealth - currentHealth);
            if (Interlocked.CompareExchange(
                    ref this._health,
                    currentHealth + restoredHealth,
                    currentHealth) == currentHealth)
            {
                return restoredHealth;
            }
        }
    }

    /// <summary>
    /// Called when this instance died.
    /// </summary>
    /// <param name="attacker">The attacker which killed this instance.</param>
    protected virtual async ValueTask OnDeathAsync(IAttacker attacker)
    {
        var player = this.GetHitNotificationTarget(attacker);

        // Before the respawn is started, because the next life begins without the damage of this one.
        var dropOwner = player is null ? null : this.GetDropOwner(player);
        if (this.ShouldRespawn)
        {
            this.RespawnAfter(this.RespawnDelay);
            if (this.CurrentMap.BossRespawns is { } bossRespawns)
            {
                await bossRespawns.SaveAsync(this).ConfigureAwait(false);
            }
        }

        await this.ForEachWorldObserverAsync<IObjectGotKilledPlugIn>(p => p.ObjectGotKilledAsync(this, attacker), true).ConfigureAwait(false);

        if (player is { })
        {
            var experienceShares = player.Party is { } party
                ? await party.DistributeExperienceAfterKillAsync(this, player).ConfigureAwait(false)
                : [new ExperienceShare(player, await player.AddExpAfterKillAsync(this).ConfigureAwait(false))];
            if (attacker == player)
            {
                await player.AfterKilledMonsterAsync().ConfigureAwait(false);
            }

            if (player.GameContext.PlugInManager.GetPlugInPoint<IAttackableGotKilledPlugIn>() is { } plugInPoint)
            {
                await plugInPoint.AttackableGotKilledAsync(this, attacker).ConfigureAwait(false);
            }

            if (!this.IsSummonedMonster && player.SelectedCharacter is { } selectedCharacter)
            {
                if (selectedCharacter.State > HeroState.Normal)
                {
                    // An outlaw can shorten its remaining state time by hunting monsters, on any map:
                    // the level of the killed monster is subtracted in seconds.
                    selectedCharacter.StateRemainingSeconds -= (int)this.Attributes[Stats.Level];
                }

                _ = this.DropItemDelayedAsync(player, dropOwner ?? player, experienceShares); // don't wait for completion.
            }
        }
    }

    /// <summary>
    /// Respawns this instance on the map.
    /// </summary>
    private async ValueTask RespawnAsync()
    {
        try
        {
            if (this.IsDisposed || this.IsDisposing)
            {
                // It got disposed while waiting for the respawn, e.g. because its spawn area was removed.
                return;
            }

            if (!this.ShouldRespawn)
            {
                await this.RemoveFromMapAndDisposeAsync().ConfigureAwait(false);
                return;
            }

            this.Initialize();
            await this.CurrentMap.RespawnAsync(this).ConfigureAwait(false);
            if (!this.ShouldRespawn)
            {
                // The event or its wave ended while this instance was added again.
                await this.CurrentMap.InitRespawnAsync(this).ConfigureAwait(false);
                await this.RemoveFromMapAndDisposeAsync().ConfigureAwait(false);
                return;
            }

            this.OnSpawn();
        }
        catch (Exception ex)
        {
            Debug.Fail(ex.Message, ex.StackTrace);
        }
    }

    private bool TryHit(uint damage, uint ownDamage, IAttacker attacker)
    {
        if (damage > 0)
        {
            this.RegisterHit(attacker);
        }

        if (ownDamage > 0)
        {
            this.OnHealthTaken(attacker, Math.Min(ownDamage, (uint)this.Health));
        }

        if (damage >= this.Health)
        {
            this.IsAlive = false;
            this.Health = 0;
            return true;
        }

        try
        {
            Interlocked.Add(ref this._health, -(int)damage);
            return false;
        }
        catch
        {
            return false;
        }
    }

    private async ValueTask HandleMoneyDropAsync(uint amount, Player killer, IReadOnlyList<ExperienceShare> experienceShares)
    {
        // Each player gets the part of the money which matches the experience they gained from the kill,
        // so that money follows the same distribution as the experience it is derived from.
        var shares = MoneyDistribution.CreateShares(amount, experienceShares);

        // We don't drop money in Devil Square, etc.
        var shouldDropMoney = killer.GameContext.Configuration.ShouldDropMoney && killer.CurrentMiniGame is null;
        if (!shouldDropMoney)
        {
            if (killer.Party is { } party)
            {
                await party.DistributeMoneyAfterKillAsync(this, killer, shares).ConfigureAwait(false);
            }
            else
            {
                _ = MoneyDistribution.TryPay(killer, amount);
            }

            return;
        }

        var droppedMoney = new DroppedMoney(amount, this.Position, this.CurrentMap, shares);
        await this.CurrentMap.AddAsync(droppedMoney).ConfigureAwait(false);
        await killer.GameContext.PlugInManager.NotifyPlugInsAsync<IMonsterMoneyDroppedPlugIn>(
            p => p.MonsterMoneyDroppedAsync(this, killer, droppedMoney),
            killer.Logger).ConfigureAwait(false);
    }

    private async ValueTask DropItemAsync(IReadOnlyList<ExperienceShare> experienceShares, Player killer, Player dropOwner)
    {
        // The money is based on the experience before any experience rate is applied. Otherwise a high
        // experience rate multiplies the money as well, up to drops which nobody can pick up because
        // they exceed the inventory money limit.
        var baseExperience = this.CalculateBaseExperience(killer.Attributes?[Stats.TotalLevel] ?? 0);
        var moneyExperience = (int)Math.Min(baseExperience, int.MaxValue);

        var (generatedItems, droppedMoney) = await this._dropGenerator.GenerateItemDropsAsync(this.Definition, moneyExperience, killer).ConfigureAwait(false);
        if (droppedMoney > 0)
        {
            await this.HandleMoneyDropAsync(droppedMoney.Value, killer, experienceShares).ConfigureAwait(false);
        }

        var firstItem = !droppedMoney.HasValue;
        var plugInPoint = killer.GameContext.PlugInManager.GetPlugInPoint<IMonsterItemDropPlugIn>();
        foreach (var item in generatedItems)
        {
            if (plugInPoint is not null)
            {
                var eventArgs = new CancelEventArgs();
                plugInPoint.ItemDropping(this, killer, item, eventArgs);
                if (eventArgs.Cancel)
                {
                    continue;
                }
            }

            Point dropCoordinates;
            if (firstItem)
            {
                dropCoordinates = this.Position;
                firstItem = false;
            }
            else
            {
                dropCoordinates = this.CurrentMap.Terrain.GetRandomCoordinate(this.Position, MaximumDropDistance);
            }

            var owners = dropOwner.Party?.PartyList.AsEnumerable() ?? dropOwner.GetAsEnumerable();
            var droppedItem = new DroppedItem(item, dropCoordinates, this.CurrentMap, null, owners);
            await this.CurrentMap.AddAsync(droppedItem).ConfigureAwait(false);
            await killer.GameContext.PlugInManager.NotifyPlugInsAsync<IMonsterItemDroppedPlugIn>(
                p => p.MonsterItemDroppedAsync(this, killer, droppedItem),
                killer.Logger).ConfigureAwait(false);
        }
    }

    private async ValueTask DropItemDelayedAsync(Player player, Player dropOwner, IReadOnlyList<ExperienceShare> experienceShares)
    {
        try
        {
            await Task.Delay(1000).ConfigureAwait(false);
            await this.DropItemAsync(experienceShares, player, dropOwner).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            player.Logger.LogDebug(ex, "Dropping an item failed after killing '{this}': {ex}", this, ex);
        }
    }
}
