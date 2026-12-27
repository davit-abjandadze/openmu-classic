// <copyright file="DuelRoom.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

using System.Threading;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Views.Duel;
using Nito.AsyncEx;

/// <summary>
/// The state of the duel.
/// </summary>
public enum DuelState
{
    /// <summary>
    /// Duel state is undefined.
    /// </summary>
    Undefined,

    /// <summary>
    /// A duel was requested.
    /// </summary>
    DuelRequested,

    /// <summary>
    /// Duel request was refused.
    /// </summary>
    DuelRefused,

    /// <summary>
    /// Duel failed to start.
    /// </summary>
    DuelStartFailed,

    /// <summary>
    /// Duel request was accepted.
    /// </summary>
    DuelAccepted,

    /// <summary>
    /// Duel has started.
    /// </summary>
    DuelStarted,

    /// <summary>
    /// Dual was cancelled.
    /// </summary>
    DuelCancelled,

    /// <summary>
    /// Duel has finished.
    /// </summary>
    DuelFinished,
}

/// <summary>
/// A class that manages a duel between two players.
/// </summary>
public sealed class DuelRoom : AsyncDisposable
{
    private readonly AsyncLock _spectatorLock = new();
    private CancellationTokenSource? _cts = new();
    private byte _scoreRequester;
    private byte _scoreOpponent;
    private int _maximumScore;
    private Player? _forfeit;
    private int _maximumSpectators;
    private int _isRequestClosed;

    /// <summary>
    /// Initializes a new instance of the <see cref="DuelRoom" /> class.
    /// </summary>
    /// <param name="area">The duel area.</param>
    /// <param name="requester">The requester.</param>
    /// <param name="opponent">The opponent.</param>
    public DuelRoom(DuelArea area, Player requester, Player opponent)
    {
        this.Area = area;
        this.Index = area.Index;
        this.Requester = requester;
        this.Opponent = opponent;
        this.CreatedAt = DateTime.UtcNow;

        this._maximumScore = requester.GameContext.Configuration.DuelConfiguration?.MaximumScore ?? 10;
        this._maximumSpectators = requester.GameContext.Configuration.DuelConfiguration?.MaximumSpectatorsPerDuelRoom ?? 10;
    }

    /// <summary>
    /// Gets the area of the duel.
    /// </summary>
    public DuelArea Area { get; }

    /// <summary>
    /// Gets the index of the area of the duel.
    /// </summary>
    public int Index { get; }

    /// <summary>
    /// Gets or sets the <see cref="DateTime"/> of the start of the duel.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Gets the player that requested the duel.
    /// </summary>
    public Player Requester { get; }

    /// <summary>
    /// Gets the player that accepted the duel.
    /// </summary>
    public Player Opponent { get; }

    /// <summary>
    /// Gets or sets the score of the player that requested the duel.
    /// </summary>
    public byte ScoreRequester
    {
        get
        {
            return this._scoreRequester;
        }
        set
        {
            this._scoreRequester = value;
            if (value >= this._maximumScore)
            {
                this.State = DuelState.DuelFinished;
            }
        }
    }

    /// <summary>
    /// Gets or sets the score of the player that accepted the duel.
    /// </summary>
    public byte ScoreOpponent
    {
        get
        {
            return this._scoreOpponent;
        }
        set
        {
            this._scoreOpponent = value;
            if (value >= this._maximumScore)
            {
                this.State = DuelState.DuelFinished;
            }
        }
    }

    // public bool IsAccepted { get; set; }

    // public bool IsFinished { get; set; }

    /// <summary>
    /// Gets or sets the state of the duel.
    /// </summary>
    public DuelState State { get; set; }

    /// <summary>
    /// Gets a lock object used to update the score of the duel.
    /// </summary>
    public AsyncLock Lock { get; } = new();

    /// <summary>
    /// Gets the duel room spectators list.
    /// </summary>
    public List<Player> Spectators { get; } = new();

    /// <summary>
    /// Gets all the players taking part in the duel, either as duelists or spectators.
    /// </summary>
    public IEnumerable<Player> AllPlayers
    {
        get
        {
            yield return this.Requester;

            yield return this.Opponent;

            for (var index = this.Spectators.Count - 1; index >= 0; index--)
            {
                var spectator = this.Spectators[index];
                yield return spectator;
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether the duel room still has spectator slots.
    /// </summary>
    public bool IsOpen => this.Spectators.Count < this._maximumSpectators;

    /// <summary>Gets or sets the combat time limit for a timed match.</summary>
    internal TimeSpan? TimeLimit { get; set; }

    /// <summary>Gets the player who left the match before its end, if any.</summary>
    internal Player? Forfeited => this._forfeit;

    /// <summary>Gets or sets the match callback receiving the winner or null on a draw.</summary>
    internal Func<Player?, ValueTask>? ReportResultAsync { get; set; }

    /// <summary>Gets or sets a value indicating whether buffs and healing by other players are blocked.</summary>
    internal bool RestrictAssistance { get; set; }

    /// <summary>
    /// Gets a value indicating whether the player is participating in the duel as a duelist.
    /// </summary>
    /// <param name="player">The player.</param>
    public bool IsDuelist(Player player)
    {
        return this.Requester == player || this.Opponent == player;
    }

    /// <summary>
    /// Removes the spectator from the room.
    /// </summary>
    /// <param name="spectator">The spectator which should be removed.</param>
    public async ValueTask RemoveSpectatorAsync(Player spectator)
    {
        using (await this._spectatorLock.LockAsync().ConfigureAwait(false))
        {
            if (!this.Spectators.Remove(spectator))
            {
                return;
            }
        }

        for (int j = this.Spectators.Count; j >= 0; --j)
        {
            var player = this.Spectators[j];
            await player.InvokeViewPlugInAsync<IDuelSpectatorRemovedPlugIn>(p => p.SpectatorRemovedAsync(spectator)).ConfigureAwait(false);
        }

        await spectator.InvokeViewPlugInAsync<IDuelEndedPlugIn>(p => p.DuelEndedAsync()).ConfigureAwait(false);
        await spectator.RemoveInvisibleEffectAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Starts the duel.
    /// </summary>
    /// <returns>A <see cref="Task"/>.</returns>
    /// <exception cref="InvalidOperationException">Occurs when one of the players has left the duel map.</exception>
    public async Task RunDuelAsync()
    {
        try
        {
            var cancellationToken = this._cts?.Token ?? default;

            // We first wait until both players are on the map
            var loading = TimeProvider.System.GetTimestamp();
            while (this.Requester.Id == default || this.Opponent.Id == default
                || (this.TimeLimit.HasValue && (this.Requester.CurrentMap is null || this.Opponent.CurrentMap is null)))
            {
                if (this.TimeLimit is { } timeout && TimeProvider.System.GetElapsedTime(loading) >= timeout)
                {
                    var firstMissing = this.Requester.Id == default || this.Requester.CurrentMap is null;
                    var secondMissing = this.Opponent.Id == default || this.Opponent.CurrentMap is null;
                    await this.CancelDuelAsync(firstMissing == secondMissing ? null : firstMissing ? this.Requester : this.Opponent).ConfigureAwait(false);
                }

                await Task.Delay(500, cancellationToken).ConfigureAwait(false);
            }

            if (this.Requester.CurrentMap?.Definition != this.Area.FirstPlayerGate?.Map
                || this.Opponent.CurrentMap?.Definition != this.Area.SecondPlayerGate?.Map)
            {
                throw new InvalidOperationException("Duel cannot start when any of the players left the duel map");
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (this.RestrictAssistance)
            {
                await this.Requester.MagicEffectList.ClearEffectsAfterDeathAsync().ConfigureAwait(false);
                await this.Opponent.MagicEffectList.ClearEffectsAfterDeathAsync().ConfigureAwait(false);
            }

            this.State = DuelState.DuelAccepted;

            for (int i = 5; i > 0; i--)
            {
                var seconds = i;
                await this.AllPlayers.ForEachAsync(p => p.ShowLocalizedGoldenMessageAsync(nameof(PlayerMessage.DuelBattleBeginsInSecondsFormat), seconds)).ConfigureAwait(false);
                await Task.Delay(1000, cancellationToken).ConfigureAwait(false);
            }

            await this.Requester.InvokeViewPlugInAsync<IShowDuelRequestResultPlugIn>(p => p.ShowDuelRequestResultAsync(DuelStartResult.Success, this.Opponent)).ConfigureAwait(false);
            await this.Opponent.InvokeViewPlugInAsync<IShowDuelRequestResultPlugIn>(p => p.ShowDuelRequestResultAsync(DuelStartResult.Success, this.Requester)).ConfigureAwait(false);

            await this.Requester.InvokeViewPlugInAsync<IShowDuelScoreUpdatePlugIn>(p => p.UpdateScoreAsync(this)).ConfigureAwait(false);
            await this.Opponent.InvokeViewPlugInAsync<IShowDuelScoreUpdatePlugIn>(p => p.UpdateScoreAsync(this)).ConfigureAwait(false);

            await this.Requester.InvokeViewPlugInAsync<IInitializeDuelPlugIn>(p => p.InitializeDuelAsync(this)).ConfigureAwait(false);
            await this.Opponent.InvokeViewPlugInAsync<IInitializeDuelPlugIn>(p => p.InitializeDuelAsync(this)).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();
            this.State = DuelState.DuelStarted;
            PvP.PvpWatcher.Current?.Duel(this, true);
            var started = TimeProvider.System.GetTimestamp();

            while (this.State is not (DuelState.DuelFinished or DuelState.DuelCancelled))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(1000, cancellationToken).ConfigureAwait(false);
                if (this.TimeLimit is { } limit && TimeProvider.System.GetElapsedTime(started) >= limit)
                {
                    using var guard = await this.Lock.LockAsync(cancellationToken).ConfigureAwait(false);
                    this.State = DuelState.DuelFinished;
                    break;
                }

                await this.SendCurrentStateToAllPlayersAsync().ConfigureAwait(false);
            }

            if (this.State is DuelState.DuelFinished)
            {
                PvP.PvpWatcher.Current?.Duel(this, false);
                if (this.ReportResultAsync is { } report)
                {
                    var winner = this.ScoreRequester == this.ScoreOpponent ? null : this.ScoreRequester > this.ScoreOpponent ? this.Requester : this.Opponent;
                    await report(winner).ConfigureAwait(false);
                    if (winner is null)
                    {
                        await this.StopDuelAsync().ConfigureAwait(false);
                        return;
                    }
                }

                await this.FinishDuelAsync().ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            if (ex is not OperationCanceledException)
            {
                this.Requester.Logger.LogError(ex, "Duel failed in room {Index}.", this.Index);
            }

            if (this.State is not DuelState.DuelFinished)
            {
                var forfeited = this._forfeit;
                this.State = DuelState.DuelCancelled;
                PvP.PvpWatcher.Current?.Duel(this, false);
                if (forfeited is not null && this.ReportResultAsync is { } report)
                {
                    await report(forfeited == this.Requester ? this.Opponent : this.Requester).ConfigureAwait(false);
                }

                await this.StopDuelAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            await this.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Closes the request, so that only one of the answer, the timeout and the logout of a player handles it.
    /// </summary>
    /// <returns><c>true</c>, if the caller has to handle it; <c>false</c>, if there is no open request anymore.</returns>
    internal bool TryCloseRequest()
        => this.State == DuelState.DuelRequested && Interlocked.Exchange(ref this._isRequestClosed, 1) == 0;

    /// <summary>
    /// Refuses the request, if nobody answered it yet. Otherwise, it would occupy the room and both players for good.
    /// </summary>
    internal async ValueTask CancelRequestAsync()
    {
        if (this.TryCloseRequest())
        {
            await this.ResetAndDisposeAsync(DuelStartResult.Refused).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Refuses the request, if nobody answers it in time, e.g. because the requested player is farming unattended.
    /// </summary>
    /// <param name="timeout">The time to answer.</param>
    internal async Task ExpireRequestAsync(TimeSpan timeout)
    {
        try
        {
            await Task.Delay(timeout, this._cts?.Token ?? new CancellationToken(true)).ConfigureAwait(false);
            await this.CancelRequestAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // It was answered.
        }
        catch (Exception ex)
        {
            this.Requester.Logger.LogError(ex, "Error when the duel request in room {Index} expired.", this.Index);
        }
    }

    /// <summary>
    /// Cancels and stops the duel.
    /// </summary>
    /// <returns>A <see cref="ValueTask"/>.</returns>
    /// <param name="leavingPlayer">The player forfeiting a rated duel, if applicable.</param>
    public async ValueTask CancelDuelAsync(Player? leavingPlayer = null)
    {
        if (this.ReportResultAsync is not null && leavingPlayer is not null && this.IsDuelist(leavingPlayer)
            && this.State is DuelState.DuelStarted or DuelState.DuelAccepted)
        {
            Interlocked.CompareExchange(ref this._forfeit, leavingPlayer, null);
        }

        if (this._cts is { } cts)
        {
            await cts.CancelAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Gets the spawn gate of the player.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The gate where the player is teleported to.</returns>
    public ExitGate? GetSpawnGate(Player player)
    {
        if (this.Opponent == player)
        {
            return this.Area.SecondPlayerGate;
        }

        if (this.Requester == player)
        {
            return this.Area.FirstPlayerGate;
        }

        return this.Area.SpectatorsGate;
    }

    /// <summary>
    /// Tries to add the player as a spectator to the duel.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>A <see cref="ValueTask"/> with the result.</returns>
    public async ValueTask<bool> TryAddSpectatorAsync(Player player)
    {
        if (this.Area.SpectatorsGate is not { } spectatorsGate)
        {
            return false;
        }

        Player[] spectators;
        using (await this._spectatorLock.LockAsync().ConfigureAwait(false))
        {
            if (this.Spectators.Count >= this._maximumSpectators)
            {
                return false;
            }

            spectators = this.Spectators.ToArray();
            this.Spectators.Add(player);
        }

        await player.AddInvisibleEffectAsync().ConfigureAwait(false);
        await player.WarpToAsync(spectatorsGate).ConfigureAwait(false);

        await player.InvokeViewPlugInAsync<IInitializeDuelPlugIn>(p => p.InitializeDuelAsync(this)).ConfigureAwait(false);
        await player.InvokeViewPlugInAsync<IDuelHealthUpdatePlugIn>(p => p.UpdateHealthAsync(this)).ConfigureAwait(false);
        await player.InvokeViewPlugInAsync<IShowDuelScoreUpdatePlugIn>(p => p.UpdateScoreAsync(this)).ConfigureAwait(false);

        // send spectator list to this player
        await player.InvokeViewPlugInAsync<IDuelSpectatorListUpdatePlugIn>(p => p.UpdateSpectatorListAsync(spectators)).ConfigureAwait(false);

        // send spectator added to all spectators of the same room
        for (int i = spectators.Length - 1; i >= 0; i--)
        {
            if (spectators[i] is { } spectator)
            {
                await spectator.InvokeViewPlugInAsync<IDuelSpectatorAddedPlugIn>(p => p.SpectatorAddedAsync(player)).ConfigureAwait(false);
            }
        }

        return true;
    }

    /// <summary>
    /// Resets and disposes of the duel room.
    /// </summary>
    /// <param name="startResult">The resuls of the duel start request.</param>
    /// <returns>A <see cref="ValueTask"/>.</returns>
    public async ValueTask ResetAndDisposeAsync(DuelStartResult startResult)
    {
        this.Requester.DuelRoom = null;
        this.Opponent.DuelRoom = null;
        await this.Requester.GameContext.DuelRoomManager.GiveBackDuelRoomAsync(this).ConfigureAwait(false);
        if (startResult == DuelStartResult.Refused)
        {
            this.State = DuelState.DuelRefused;
            await this.Requester.InvokeViewPlugInAsync<IShowDuelRequestResultPlugIn>(p => p.ShowDuelRequestResultAsync(startResult, this.Opponent)).ConfigureAwait(false);
        }
        else if (startResult != DuelStartResult.Undefined)
        {
            this.State = DuelState.DuelStartFailed;
            await this.Requester.InvokeViewPlugInAsync<IDuelEndedPlugIn>(p => p.DuelEndedAsync()).ConfigureAwait(false);
            await this.Opponent.InvokeViewPlugInAsync<IDuelEndedPlugIn>(p => p.DuelEndedAsync()).ConfigureAwait(false);

            await this.Requester.InvokeViewPlugInAsync<IShowDuelRequestResultPlugIn>(p => p.ShowDuelRequestResultAsync(startResult, this.Opponent)).ConfigureAwait(false);
            await this.Opponent.InvokeViewPlugInAsync<IShowDuelRequestResultPlugIn>(p => p.ShowDuelRequestResultAsync(startResult, this.Requester)).ConfigureAwait(false);
        }
        else
        {
            await this.Requester.InvokeViewPlugInAsync<IDuelEndedPlugIn>(p => p.DuelEndedAsync()).ConfigureAwait(false);
            await this.Opponent.InvokeViewPlugInAsync<IDuelEndedPlugIn>(p => p.DuelEndedAsync()).ConfigureAwait(false);
        }

        await this.DisposeAsyncCore().ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override async ValueTask DisposeAsyncCore()
    {
        if (Interlocked.Exchange(ref this._cts, null) is not { } cts)
        {
            return;
        }

        await cts.CancelAsync().ConfigureAwait(false);

        if (this.State >= DuelState.DuelAccepted)
        {
            await this.MovePlayersToExitAsync().ConfigureAwait(false);

            await this.Requester.GameContext.DuelRoomManager.GiveBackDuelRoomAsync(this).ConfigureAwait(false);
        }

        this.AllPlayers.Where(p => p.DuelRoom == this).ForEach(p => p.DuelRoom = null);
        cts.Dispose();

        await base.DisposeAsyncCore().ConfigureAwait(false);
    }

    private async ValueTask MovePlayersToExitAsync()
    {
        var duelConfig = this.Requester.GameContext.Configuration.DuelConfiguration;
        var exitGate = duelConfig?.Exit;
        var duelArenaMapNumber = this.Area.FirstPlayerGate?.Map?.Number;

        var players = this.AllPlayers
            .Where(p => p.CurrentMap?.MapId == duelArenaMapNumber || (p.DuelRoom == this && p.OlympiadReturn is not null));

        foreach (var player in players)
        {
            try
            {
                if (player.DuelRoom == this && player.OlympiadReturn is { } trip)
                {
                    await trip.ReturnAsync(player).ConfigureAwait(false);
                }
                else if (exitGate is not null && !this.IsDuelist(player))
                {
                    await player.WarpToAsync(exitGate).ConfigureAwait(false);
                }
                else
                {
                    await player.WarpToSafezoneAsync().ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                player.Logger.LogError(ex, "Unexpected error when moving player away from duel arena.");
            }
        }
    }

    private async ValueTask NotifyDuelFinishedAsync()
    {
        var winner = this.ScoreRequester > this.ScoreOpponent ? this.Requester : this.Opponent;
        var loser = this.Requester == winner ? this.Opponent : this.Requester;
        await this.AllPlayers.ForEachAsync(player => player.InvokeViewPlugInAsync<IDuelFinishedPlugIn>(p => p.DuelFinishedAsync(winner, loser))).ConfigureAwait(false);
        if (winner.GameContext.PlugInManager.GetPlugInPoint<IDuelWonPlugIn>() is { } plugInPoint)
        {
            await plugInPoint.DuelWonAsync(winner, loser).ConfigureAwait(false);
        }
    }

    private async ValueTask SendCurrentStateToAllPlayersAsync()
    {
        await this.AllPlayers.ForEachAsync(p => p.InvokeViewPlugInAsync<IShowDuelScoreUpdatePlugIn>(p => p.UpdateScoreAsync(this))).ConfigureAwait(false);

        for (var index = this.Spectators.Count - 1; index >= 0; index--)
        {
            var spectator = this.Spectators[index];
            await spectator.InvokeViewPlugInAsync<IDuelHealthUpdatePlugIn>(p => p.UpdateHealthAsync(this)).ConfigureAwait(false);
        }
    }

    private async ValueTask StopDuelAsync()
    {
        await this.Opponent.ResetPetBehaviorAsync().ConfigureAwait(false);
        await this.Requester.ResetPetBehaviorAsync().ConfigureAwait(false);

        if (this.ReportResultAsync is null)
        {
            await this.ResetAndDisposeAsync(DuelStartResult.Undefined).ConfigureAwait(false);
        }

        await this.AllPlayers.ForEachAsync(player => player.InvokeViewPlugInAsync<IDuelEndedPlugIn>(p => p.DuelEndedAsync())).ConfigureAwait(false);
    }

    private async ValueTask FinishDuelAsync()
    {
        await this.Opponent.ResetPetBehaviorAsync().ConfigureAwait(false);
        await this.Requester.ResetPetBehaviorAsync().ConfigureAwait(false);

        await this.NotifyDuelFinishedAsync().ConfigureAwait(false);
        await Task.Delay(10000, default).ConfigureAwait(false);
        if (this.ReportResultAsync is null)
        {
            // Matched players return once during disposal, after the client leaves duel mode.
            await this.MovePlayersToExitAsync().ConfigureAwait(false);
        }

        // Without it, the client stays in its duel mode and only lets the player attack the former opponent.
        await this.AllPlayers.ForEachAsync(player => player.InvokeViewPlugInAsync<IDuelEndedPlugIn>(p => p.DuelEndedAsync())).ConfigureAwait(false);
    }
}
