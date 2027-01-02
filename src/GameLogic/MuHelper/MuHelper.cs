// <copyright file="MuHelper.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.MuHelper;

using System.Diagnostics;
using System.Threading;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.Views.MuHelper;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Implements the logic of the 'MU Helper'.
/// </summary>
public class MuHelper : AsyncDisposable
{
    /// <summary>
    /// The <see cref="IElement"/> which is added to the players <see cref="IAttributeSystem"/>
    /// when the MU Helper is active.
    /// </summary>
    private static readonly IElement ActiveElement = new ConstantElement(1);

    /// <summary>
    /// Associated player.
    /// </summary>
    private readonly Player _player;

    /// <summary>
    /// The current configuration.
    /// </summary>
    private readonly MuHelperConfiguration _configuration;

    /// <summary>
    /// Stops the current run. As long as it's set, the helper is running; who takes it away with
    /// <see cref="EndRunAsync"/>, ends the run.
    /// </summary>
    private CancellationTokenSource? _stopCts;
    private Task? _runTask;
    private DateTime _startTimestamp;

    /// <summary>
    /// Whether the player was told already that an offline leveling session wouldn't pick up items.
    /// </summary>
    private bool _isOfflinePickupHintShown;

    /// <summary>
    /// Initializes a new instance of the <see cref="MuHelper"/> class.
    /// </summary>
    /// <param name="player">current player.</param>
    public MuHelper(Player player)
    {
        this._player = player;
        this._configuration = this._player.GameContext.FeaturePlugIns.GetPlugIn<MuHelperFeaturePlugIn>()?.Configuration ?? new MuHelperConfiguration();
    }

    /// <summary>
    /// Gets the time of the start in UTC, on which the current cost depends; or <c>null</c>, if the helper isn't running.
    /// </summary>
    internal DateTime? StartedAtUtc => this._stopCts is null ? null : this._startTimestamp;

    /// <summary>
    /// Gets the place where the player was at the start. The client hunts around it, if it's set to return to the original position.
    /// </summary>
    internal Point Origin { get; private set; }

    /// <summary>
    /// Start Mu Helper.
    /// </summary>
    public ValueTask<bool> TryStartAsync() => this.StartAsync(null);

    /// <summary>
    /// Stops the MU Helper.
    /// </summary>
    public async ValueTask StopAsync()
    {
        if (this._stopCts is not { } stopCts)
        {
            return;
        }

        try
        {
            await stopCts.CancelAsync().ConfigureAwait(false);
            if (this._runTask is { } runTask)
            {
                // Never called by the loop itself, which would wait for its own end then, see TryCollectAsync.
                await runTask.ConfigureAwait(false);
            }

            await this.EndRunAsync(stopCts).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            this._player.Logger.LogWarning(ex, "Exception during stopping the mu helper for {CharacterName}: {Error}", this._player.Name, ex.Message);
        }
    }

    /// <summary>Stops the client and preserves paid play time for the return from the arena.</summary>
    internal async ValueTask<TimeSpan?> PauseAsync()
    {
        if (this._stopCts is null)
        {
            return null;
        }

        var elapsed = DateTime.UtcNow - this._startTimestamp;
        await this.StopAsync().ConfigureAwait(false);
        return elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed;
    }

    /// <summary>Continues the interrupted session without a second start fee.</summary>
    /// <param name="elapsed">Time spent farming before the match.</param>
    internal ValueTask<bool> ResumeAsync(TimeSpan elapsed) => this.StartAsync(elapsed);

    /// <inheritdoc />
    protected override async ValueTask DisposeAsyncCore()
    {
        await this.StopAsync().ConfigureAwait(false);
    }

    private async ValueTask<bool> StartAsync(TimeSpan? elapsed)
    {
        if (this._player.OlympiadReturn is not null)
        {
            return false;
        }

        if (this._stopCts is not null)
        {
            await this._player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.MuHelperAlreadyRunning)).ConfigureAwait(false);
            return false;
        }

        if (this._player.Level < this._configuration.MinLevel)
        {
            await this._player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.MuHelperMinimumLevel), this._configuration.MinLevel).ConfigureAwait(false);
            return false;
        }

        if (this._player.Level > this._configuration.MaxLevel)
        {
            await this._player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.MuHelperMaximumLevel), this._configuration.MaxLevel).ConfigureAwait(false);
            return false;
        }

        this._startTimestamp = DateTime.UtcNow - elapsed.GetValueOrDefault();
        this.Origin = this._player.Position;
        var requiredMoney = elapsed.HasValue ? 0 : this.CalculateRequiredMoney();

        if (!elapsed.HasValue && !this._player.TryRemoveMoney(requiredMoney))
        {
            await this._player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.MuHelperRequiresMoney), requiredMoney).ConfigureAwait(false);
            return false;
        }

        await this._player.InvokeViewPlugInAsync<IMuHelperStatusUpdatePlugIn>(p => p.StartAsync()).ConfigureAwait(false);
        if (!elapsed.HasValue)
        {
            await this._player.InvokeViewPlugInAsync<IMuHelperStatusUpdatePlugIn>(p => p.ConsumeMoneyAsync((uint)requiredMoney)).ConfigureAwait(false);
        }

        this._player.Attributes?.AddElement(ActiveElement, Stats.IsMuHelperActive);
        var stopCts = new CancellationTokenSource();
        this._stopCts = stopCts;
        this._runTask = this.RunLoopAsync(stopCts, elapsed.GetValueOrDefault());
        await this.ShowOfflinePickupHintAsync().ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Tells the player once that an offline leveling session wouldn't pick up items for its account.
    /// </summary>
    /// <remarks>
    /// It's shown here and not at <c>/offlevel</c>, because that closes the game client at once. An offline
    /// leveling session needs a running MU Helper, so every player gets to see it before.
    /// </remarks>
    private async ValueTask ShowOfflinePickupHintAsync()
    {
        if (this._isOfflinePickupHintShown
            || this._player.Account is not { } account
            || this._configuration.PicksUpItemsOffline(account))
        {
            return;
        }

        this._isOfflinePickupHintShown = true;
        await this._player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OfflineLevelingItemsOnlyForVip)).ConfigureAwait(false);
    }

    private int CalculateRequiredMoney() =>
        MuHelperZenCostCalculator.Calculate(this._player, this._configuration, this._startTimestamp);

    /// <summary>
    /// Ends the run, once: the player may stop the helper at the same moment in which the zen runs out.
    /// </summary>
    /// <param name="stopCts">The source which belongs to the run.</param>
    private async ValueTask EndRunAsync(CancellationTokenSource stopCts)
    {
        if (Interlocked.CompareExchange(ref this._stopCts, null, stopCts) != stopCts)
        {
            return;
        }

        // It isn't disposed, because StopAsync may be about to cancel it. It has neither a timer nor a wait handle.
        this._player.Attributes?.RemoveElement(ActiveElement, Stats.IsMuHelperActive);
        await this._player.InvokeViewPlugInAsync<IMuHelperStatusUpdatePlugIn>(p => p.StopAsync()).ConfigureAwait(false);
    }

    private async Task RunLoopAsync(CancellationTokenSource stopCts, TimeSpan elapsed)
    {
        var cancellationToken = stopCts.Token;
        try
        {
            if (this._configuration.PayInterval <= TimeSpan.Zero)
            {
                this._player.Logger.LogDebug("MU Helper PayInterval is {PayInterval}. Stopping for {CharacterName}.", this._configuration.PayInterval, this._player.Name);
                return;
            }

            var interval = this._configuration.PayInterval;
            var remaining = interval - TimeSpan.FromTicks(elapsed.Ticks % interval.Ticks);
            using var timer = new PeriodicTimer(remaining < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : remaining);
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false);
                if (timer.Period != interval)
                {
                    timer.Period = interval;
                }

                if (!await this.TryCollectAsync(stopCts).ConfigureAwait(false))
                {
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // expected when StopAsync cancels the token.
        }
        catch (Exception ex)
        {
            Debug.Fail(ex.Message, ex.StackTrace);
        }
    }

    /// <summary>
    /// Performs the money collection. Without enough money, the run ends.
    /// </summary>
    /// <remarks>
    /// The run is ended without <see cref="StopAsync"/>, because that waits for the loop which calls this. It waited for
    /// itself forever then, and everything which stops the helper, too: the player couldn't be removed from the game
    /// anymore, so the account stayed logged in until the restart of the server.
    /// </remarks>
    /// <param name="stopCts">The source which belongs to the run.</param>
    /// <returns><c>true</c>, if the helper goes on.</returns>
    private async ValueTask<bool> TryCollectAsync(CancellationTokenSource stopCts)
    {
        var amount = this.CalculateRequiredMoney();
        if (amount <= 0)
        {
            return true;
        }

        if (this._player.TryRemoveMoney(amount))
        {
            await this._player.InvokeViewPlugInAsync<IMuHelperStatusUpdatePlugIn>(p => p.ConsumeMoneyAsync((uint)amount)).ConfigureAwait(false);
            return true;
        }

        await this.EndRunAsync(stopCts).ConfigureAwait(false);
        await this._player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.MuHelperRequiresMoney), amount).ConfigureAwait(false);
        return false;
    }
}
