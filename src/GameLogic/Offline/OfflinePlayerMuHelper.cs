// <copyright file="OfflinePlayerMuHelper.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Offline;

using System.Threading;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MuHelper;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Server-side intelligence that drives an <see cref="OfflinePlayer"/> after the real
/// client disconnects. Mirrors the C++ <c>CMuHelper::Work()</c> loop including:
/// <list type="bullet">
///   <item>Basic / conditional / combo skill attack selection</item>
///   <item>Buff application (up to 3 configured buff skills)</item>
///   <item>Heal / drain-life based on HP %</item>
///   <item>The way to the hunting ground, before the first attack</item>
///   <item>Return-to-origin regrouping</item>
///   <item>Item pickup (Zen, Jewels, Excellent, Ancient, and named extra items)</item>
///   <item>Skill and movement animations broadcast to nearby observers</item>
///   <item>Pet control</item>
/// </list>
/// </summary>
public sealed class OfflinePlayerMuHelper : AsyncDisposable
{
    private readonly OfflinePlayer _player;

    private readonly CombatHandler _combatHandler;
    private readonly BuffHandler _buffHandler;
    private readonly ItemPickupHandler _itemPickupHandler;
    private readonly MovementHandler _movementHandler;
    private readonly RepairHandler _repairHandler;
    private readonly ZenConsumptionHandler _zenHandler;
    private readonly HealingHandler _healingHandler;
    private readonly PetHandler _petHandler;
    private readonly CancellationTokenSource _cts = new();
    private readonly EventHandler<DeathInformation> _deathHandler;
    private readonly PeriodicTimer _timer = new(TimeSpan.FromMilliseconds(500));

    /// <summary>
    /// The maximum duration of this session; <see cref="TimeSpan.Zero"/> means unlimited.
    /// See <see cref="GetMaximumSessionDuration"/>.
    /// </summary>
    private readonly TimeSpan _maximumSessionDuration;

    private Task? _loopTask;

    private bool _isDead;
    private bool _resumeAfterSwing;

    /// <summary>
    /// Whether the session stop was requested already (1) or not (0), see <see cref="RequestSessionStop"/>.
    /// </summary>
    private int _isStopRequested;

    /// <summary>
    /// Initializes a new instance of the <see cref="OfflinePlayerMuHelper"/> class.
    /// </summary>
    /// <param name="player">The offline player.</param>
    public OfflinePlayerMuHelper(OfflinePlayer player)
    {
        this._player = player;
        var config = player.MuHelperSettings;

        this._buffHandler = new BuffHandler(player, config);
        this._healingHandler = new HealingHandler(player, config);
        this._movementHandler = new MovementHandler(player, config);
        this._itemPickupHandler = new ItemPickupHandler(player, config, this._movementHandler, PicksUpOnlyMoney(player));
        this._combatHandler = new CombatHandler(player, config, this._movementHandler);
        this._repairHandler = new RepairHandler(player, config);
        this._zenHandler = new ZenConsumptionHandler(player);
        this._petHandler = new PetHandler(player, config);
        this._maximumSessionDuration = GetMaximumSessionDuration(player);

        if (config is null)
        {
            this._player.Logger.LogDebug("Offline player started for {CharacterName} without a valid MU Helper configuration.", this._player.Name);
        }
        else
        {
            this._player.Logger.LogDebug("Offline player configuration for {CharacterName}: MuHelperSettings={Settings}.", this._player.Name, config);
        }

        this._deathHandler = (_, e) => this.OnPlayerDied(e);
        this._player.Died += this._deathHandler;
    }

    /// <summary>Starts the AI loop and a separate pet AI.</summary>
    public void Start()
    {
        _ = this._petHandler.InitializeAsync();
        this._loopTask = this.RunLoopAsync(this._cts.Token);
    }

    /// <inheritdoc />
    protected override async ValueTask DisposeAsyncCore()
    {
        this._timer.Dispose();
        await this._cts.CancelAsync().ConfigureAwait(false);

        if (this._loopTask is { } loopTask)
        {
            try
            {
                await loopTask.ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                // Expected during shutdown.
            }
            catch (Exception ex)
            {
                this._player.Logger.LogError(ex, "Error in offline player helper loop task for {AccountLoginName}.", this._player.AccountLoginName);
            }
        }

        await this._petHandler.StopAsync().ConfigureAwait(false);
        await base.DisposeAsyncCore().ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this._player.Died -= this._deathHandler;
            this._cts.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Gets the maximum duration of the offline session of the player, from the <see cref="MuHelperConfiguration"/>.
    /// </summary>
    /// <param name="player">The offline player.</param>
    /// <returns>The maximum duration; <see cref="TimeSpan.Zero"/> means unlimited.</returns>
    /// <remarks>
    /// Bots are not limited - they play until they are stopped. The VIP status is decided once, when the
    /// session starts: a VIP grant which expires during the session doesn't cut it short.
    /// </remarks>
    private static TimeSpan GetMaximumSessionDuration(OfflinePlayer player)
    {
        if (player.Account is not { IsBot: false } account)
        {
            return TimeSpan.Zero;
        }

        return GetConfiguration(player).GetMaximumOfflineSessionDuration(account);
    }

    /// <summary>
    /// Determines whether the offline session of the player only picks up Zen, but no items, see
    /// <see cref="MuHelperConfiguration.OfflineItemPickupOnlyForVip"/>. Like the maximum duration, it's decided once,
    /// when the session starts.
    /// </summary>
    /// <param name="player">The offline player.</param>
    /// <returns><c>true</c>, if the session only picks up Zen.</returns>
    private static bool PicksUpOnlyMoney(OfflinePlayer player)
        => player.Account is { } account && !GetConfiguration(player).PicksUpItemsOffline(account);

    private static MuHelperConfiguration GetConfiguration(OfflinePlayer player)
        => player.GameContext.FeaturePlugIns.GetPlugIn<MuHelperFeaturePlugIn>()?.Configuration
           ?? new MuHelperConfiguration();

    private void OnPlayerDied(DeathInformation e)
    {
        this._player.Logger.LogDebug("Offline player '{Name}' died. Killer: {KillerName}.", this._player.Name, e.KillerName);
        this._isDead = true;

        // Do not cancel the loop here: a bot needs to keep ticking so it can resume after respawning.
        // For a normal offline session the tick stops the session on respawn, which disposes (and cancels) this helper.
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        // Randomize the loop phase, so hundreds of concurrently started players don't all tick on the
        // same 500ms boundary - smoother server load and less robotic synchrony between them.
        await Task.Delay(Rand.NextInt(0, 500), cancellationToken).ConfigureAwait(false);

        if (this._player is Bots.BotPlayer)
        {
            await this.RunBotLoopAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        while (await this._timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await this.SafeTickAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task RunBotLoopAsync(CancellationToken cancellationToken)
    {
        // Keep maintenance on the normal helper cadence. A separate wake-up for a completed
        // swing avoids rounding every weapon speed up to a multiple of half a second.
        var nextHelper = Environment.TickCount64;
        var handledSwing = 0L;
        while (!cancellationToken.IsCancellationRequested)
        {
            var swing = this._player.BotAttackEnd;
            var due = swing > handledSwing ? Math.Min(nextHelper, swing) : nextHelper;
            var wait = due - Environment.TickCount64;
            if (wait > 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(wait), cancellationToken).ConfigureAwait(false);
                continue;
            }

            var now = Environment.TickCount64;
            var attackOnly = now < nextHelper;
            if (!attackOnly)
            {
                nextHelper = now + (long)this._timer.Period.TotalMilliseconds;
            }

            if (swing <= now)
            {
                handledSwing = swing;
            }

            await this.SafeTickAsync(cancellationToken, attackOnly).ConfigureAwait(false);
        }
    }

    private async Task SafeTickAsync(CancellationToken cancellationToken, bool attackOnly = false)
    {
        try
        {
            // Run the whole tick under the player's persistence lock so its structural mutations
            // (loot pickup, combat ammo/pet destruction, queued equip/jewel actions) never overlap
            // this bot's periodic progress save, which runs on a separate timer. The tick has no
            // internal delays, so the lock is held only for its brief duration.
            await this._player.RunPersistenceExclusiveAsync(() => this.TickAsync(cancellationToken, attackOnly)).ConfigureAwait(false);
            this._player.OnAiTickSucceeded();
        }
        catch (OperationCanceledException)
        {
            // expected during shutdown
        }
        catch (Exception ex)
        {
            this._player.Logger.LogError(ex, "Error in offline player helper tick for {AccountLoginName}.", this._player.AccountLoginName);
            this._player.OnAiTickFailed();
        }
    }

    private async ValueTask TickAsync(CancellationToken cancellationToken, bool attackOnly)
    {
        if (attackOnly)
        {
            if (!cancellationToken.IsCancellationRequested && Volatile.Read(ref this._isStopRequested) == 0
                && !this._isDead && this._player.IsAlive && !this._player.IsWalking
                && this._player.PlayerState.CurrentState == PlayerState.EnteredWorld
                && this._combatHandler.SkillCooldownTicks == 0)
            {
                if (this._resumeAfterSwing)
                {
                    await this.FinishHelperTickAsync().ConfigureAwait(false);
                }
                else
                {
                    await this._combatHandler.PerformAttackAsync().ConfigureAwait(false);
                }
            }

            return;
        }

        // Actions queued from outside the tick (e.g. skill learning on level-up) run here, serialized
        // with the combat handler - so nothing mutates the skill list while combat is enumerating it.
        await this._player.DrainPendingBotActionsAsync().ConfigureAwait(false);

        if (this.HandleDeath())
        {
            return;
        }

        if (cancellationToken.IsCancellationRequested || Volatile.Read(ref this._isStopRequested) != 0)
        {
            return;
        }

        if (this._player.PlayerState.CurrentState != PlayerState.EnteredWorld)
        {
            return;
        }

        if (this._maximumSessionDuration > TimeSpan.Zero
            && DateTime.UtcNow - this._player.StartTimestamp >= this._maximumSessionDuration)
        {
            this.RequestSessionStop("Offline player reached the maximum session duration. Stopping session for {0}.");
            await this.PublishEndAsync(OfflineSessionEndReason.TimeOver).ConfigureAwait(false);
            return;
        }

        if (!await this._zenHandler.DeductZenAsync().ConfigureAwait(false))
        {
            this.RequestSessionStop("Offline player ran out of zen. Stopping session for {0}.");
            await this.PublishEndAsync(OfflineSessionEndReason.OutOfZen).ConfigureAwait(false);
            return;
        }

        await this._repairHandler.PerformRepairsAsync().ConfigureAwait(false);
        await this._petHandler.CheckPetDurabilityAsync().ConfigureAwait(false);

        if (this.IsOnSkillCooldown())
        {
            return;
        }

        if (Environment.TickCount64 < this._player.BotAttackEnd)
        {
            // Resume healing, buffs and loot collection before starting another swing.
            this._resumeAfterSwing = true;
            return;
        }

        await this.FinishHelperTickAsync().ConfigureAwait(false);
    }

    private async ValueTask FinishHelperTickAsync()
    {
        this._resumeAfterSwing = false;

        // CMuHelper::Work() order: Buff → RecoverHealth → ObtainItem → Regroup → Attack.
        if (!await this._buffHandler.PerformBuffsAsync().ConfigureAwait(false))
        {
            return;
        }

        await this._healingHandler.PerformHealthRecoveryAsync().ConfigureAwait(false);
        if (await this._movementHandler.WalkToHuntingGroundAsync().ConfigureAwait(false))
        {
            return;
        }

        await this._combatHandler.PerformDrainLifeRecoveryAsync().ConfigureAwait(false);
        if (Environment.TickCount64 < this._player.BotAttackEnd)
        {
            return;
        }

        await this._itemPickupHandler.PickupItemsAsync().ConfigureAwait(false);

        if (this._player.IsWalking)
        {
            return;
        }

        if (!await this._movementHandler.RegroupAsync().ConfigureAwait(false))
        {
            return;
        }

        await this._combatHandler.PerformAttackAsync().ConfigureAwait(false);
    }

    private bool HandleDeath()
    {
        if (this._isDead)
        {
            if (!this._player.IsAlive)
            {
                // Player hasn't respawned yet, skip the tick and check again on the next interval.
                return true;
            }

            if (this._player.RespawnAndContinue)
            {
                // Bots keep playing: reset the death state and re-anchor the hunting origin to the respawn
                // position so the navigator picks a fresh hunting ground from where the bot came back to life.
                // A death by a player's hand may have left a pending revenge - arm it now (the navigator
                // then marches the bot back to its death site instead of picking a hunting ground).
                this._isDead = false;
                this._player.HuntingOrigin = this._player.Position;
                this._player.HuntingSpot = null;
                this._player.ArmRevengeAfterRespawn();
                this._player.Logger.LogInformation("Bot '{Name}' respawned; resuming.", this._player.Name);
                return false;
            }

            this.RequestSessionStop("Offline player died and successfully respawned. Stopping session for {0}.");
            return true;
        }

        return false;
    }

    /// <summary>
    /// Stops the offline session, once. The stop runs on its own task: it disposes this helper, which waits
    /// for the loop task to end - and the loop task is the one which runs the tick calling this. Awaited
    /// from the tick, the stop waited for itself forever, so the player was never disposed.
    /// </summary>
    /// <param name="logMessage">The message to log, with the login name as its only argument.</param>
    private void RequestSessionStop(string logMessage)
    {
        if (this._player.Account?.LoginName is not { } loginName
            || Interlocked.Exchange(ref this._isStopRequested, 1) != 0)
        {
            return;
        }

        this._player.Logger.LogInformation(logMessage, loginName);
        var manager = this._player.GameContext.OfflinePlayerManager;
        var logger = this._player.Logger;
        _ = Task.Run(async () =>
        {
            try
            {
                await manager.StopAsync(loginName).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error stopping the offline session of {0}.", loginName);
            }
        });
    }

    /// <summary>
    /// Publishes that the session ended although the character is alive, so that its player can get a message about it.
    /// </summary>
    private ValueTask PublishEndAsync(OfflineSessionEndReason reason)
        => this._player is { GameContext: IGameServerContext context, Account.IsBot: false, SelectedCharacter.Name: { } characterName }
            ? context.EventPublisher.GameEventAsync(new OfflineSessionEndedEvent(context.Id, DateTime.UtcNow, characterName, reason))
            : ValueTask.CompletedTask;

    private bool IsOnSkillCooldown()
    {
        if (this._combatHandler.SkillCooldownTicks > 0)
        {
            this._combatHandler.DecrementCooldown();
            return true;
        }

        return false;
    }
}
