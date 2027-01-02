// <copyright file="PlayerPersistence.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

using System.Threading;
using MUnique.OpenMU.Persistence;
using Nito.AsyncEx;

/// <summary>
/// Serializes the context mutations of a <see cref="Player"/> against its progress saves.
/// </summary>
/// <remarks>
/// The periodic progress save (<see cref="PlugIns.PeriodicSaveProgressPlugIn"/>) runs on an
/// independent timer flow. Action handlers mutate tracked entities with plain field/collection
/// writes (e.g. crafting toggling <c>item.ItemOptions</c>) which bypass the persistence context's
/// own lock; if such a mutation runs while <see cref="IContext.SaveChangesAsync"/> enumerates the
/// change tracker, the save throws (collection-modified / DbUpdateConcurrency) and every following
/// save fails too, so the whole session is lost on relog. Serializing the packet handler funnel
/// and the save against each other closes that window. The lock is re-entrant per asynchronous
/// flow, so an inline save inside an already-serialized handler does not deadlock.
/// <para>
/// Invariant: never acquire another player's persistence lock (via their
/// <see cref="Player.SaveProgressAsync"/> or <see cref="RunExclusiveAsync{T}"/>) from inside a
/// packet handler, which already holds this player's lock. An operation which changes two players,
/// like the purchase in a personal store, takes both locks with <see cref="TryRunExclusiveWithAsync"/>:
/// always in the same order, whoever starts it, and with a limited wait. So it can't be part of a
/// deadlock, not even together with the few older callers which save another player in their own flow
/// (e.g. the trade accept, which can't form a cycle on its own, because a trade has a single accepting side).
/// </para>
/// <para>
/// The <see cref="IShopStorage.StoreLock"/> comes after the persistence locks: it may be taken while
/// holding them, but none of them may be waited for while holding it.
/// </para>
/// </remarks>
internal sealed class PlayerPersistence
{
    private static long _lastOrder;

    private readonly Player _player;

    private readonly AsyncLock _lock = new();

    /// <summary>
    /// The place of this instance in the order in which the locks of two players are taken.
    /// </summary>
    private readonly long _order = Interlocked.Increment(ref _lastOrder);

    /// <summary>
    /// Tracks, per asynchronous flow, whether <see cref="_lock"/> is already held, so the
    /// lock can be re-entered (Nito's <see cref="AsyncLock"/> is not reentrant). It is an instance
    /// field on purpose: reentrancy must be tracked per player, so a flow holding player A's lock
    /// still acquires player B's lock (e.g. during a trade) instead of wrongly skipping it.
    /// </summary>
    private readonly AsyncLocal<bool> _lockHeld = new();

    /// <summary>
    /// Protects <see cref="_runningSaves"/> and <see cref="_isSavingGivenUp"/>.
    /// </summary>
    private readonly object _saveStateLock = new();

    /// <summary>
    /// The number of saves which write to the database right now.
    /// </summary>
    private int _runningSaves;

    /// <summary>
    /// Whether the progress isn't saved anymore, see <see cref="TryGiveUpSaving"/>.
    /// </summary>
    private bool _isSavingGivenUp;

    /// <summary>
    /// Releases <see cref="_lock"/>. It's only accessed by the flow which holds the lock.
    /// </summary>
    private IDisposable? _lockKey;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlayerPersistence"/> class.
    /// </summary>
    /// <param name="player">The player.</param>
    public PlayerPersistence(Player player)
    {
        this._player = player;
    }

    /// <summary>
    /// Saves the progress of the player.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success of the save operation.</returns>
    public async ValueTask<bool> SaveProgressAsync(CancellationToken cancellationToken = default)
    {
        if (this._player.IsTemplatePlayer)
        {
            return true;
        }

        return await this.RunExclusiveAsync(() => this.SaveAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Gives up to save the progress of the player for good, unless a save is writing to the database right now.
    /// </summary>
    /// <remarks>
    /// It's for a session which hangs, before its account is released for the next login. Otherwise, the session could
    /// go on later and write its old state over the progress of the next one.
    /// It doesn't wait for the lock, because that's usually held by what hangs.
    /// </remarks>
    /// <returns><c>true</c>, if nothing will be saved anymore; <c>false</c>, if a save is running.</returns>
    public bool TryGiveUpSaving()
    {
        lock (this._saveStateLock)
        {
            if (this._runningSaves > 0)
            {
                return false;
            }

            this._isSavingGivenUp = true;
            return true;
        }
    }

    /// <summary>
    /// Runs the given operation while holding this player's persistence lock, so that context
    /// mutations and progress saves for the player never run concurrently.
    /// </summary>
    /// <typeparam name="T">The result type of the operation.</typeparam>
    /// <param name="operation">The operation to run exclusively.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result of the operation.</returns>
    public async ValueTask<T> RunExclusiveAsync<T>(Func<ValueTask<T>> operation, CancellationToken cancellationToken = default)
    {
        if (this._lockHeld.Value)
        {
            return await operation().ConfigureAwait(false);
        }

        this.Enter(await this._lock.LockAsync(cancellationToken).ConfigureAwait(false));
        try
        {
            return await operation().ConfigureAwait(false);
        }
        finally
        {
            this.Exit();
        }
    }

    /// <summary>
    /// Runs the given operation while holding this player's persistence lock.
    /// </summary>
    /// <param name="operation">The operation to run exclusively.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A value task which completes when the operation completed.</returns>
    public async ValueTask RunExclusiveAsync(Func<ValueTask> operation, CancellationToken cancellationToken = default)
    {
        if (this._lockHeld.Value)
        {
            await operation().ConfigureAwait(false);
            return;
        }

        this.Enter(await this._lock.LockAsync(cancellationToken).ConfigureAwait(false));
        try
        {
            await operation().ConfigureAwait(false);
        }
        finally
        {
            this.Exit();
        }
    }

    /// <summary>
    /// Runs the given operation while holding the persistence locks of this and another player.
    /// </summary>
    /// <remarks>
    /// The locks are always taken in the same order, so two players who do something with each other at the
    /// same time don't wait for each other forever. When the calling flow already holds one of the locks, e.g.
    /// because it handles a packet, that lock is released first and taken again afterwards. Another flow may
    /// change the player in between, so everything which was checked before must be checked again in the operation.
    /// </remarks>
    /// <param name="other">The persistence of the other player.</param>
    /// <param name="operation">The operation to run exclusively.</param>
    /// <param name="maximumWait">The maximum time to wait for both locks.</param>
    /// <returns><c>true</c>, if the operation ran; <c>false</c>, if one of the players was busy for too long, so that it didn't run.</returns>
    public async ValueTask<bool> TryRunExclusiveWithAsync(PlayerPersistence other, Func<ValueTask> operation, TimeSpan maximumWait)
    {
        if (this == other || (this._lockHeld.Value && other._lockHeld.Value))
        {
            await this.RunExclusiveAsync(operation).ConfigureAwait(false);
            return true;
        }

        var held = this._lockHeld.Value ? this : other._lockHeld.Value ? other : null;
        held?.Exit();
        try
        {
            var (first, second) = this._order < other._order ? (this, other) : (other, this);
            using var timeout = new CancellationTokenSource(maximumWait);
            if (await first.TryLockAsync(timeout.Token).ConfigureAwait(false) is not { } firstKey)
            {
                return false;
            }

            first.Enter(firstKey);
            try
            {
                if (await second.TryLockAsync(timeout.Token).ConfigureAwait(false) is not { } secondKey)
                {
                    return false;
                }

                second.Enter(secondKey);
                try
                {
                    await operation().ConfigureAwait(false);
                    return true;
                }
                finally
                {
                    second.Exit();
                }
            }
            finally
            {
                first.Exit();
            }
        }
        finally
        {
            // No other lock is held here, so this wait can't be part of a deadlock.
            held?.Enter(await held._lock.LockAsync().ConfigureAwait(false));
        }
    }

    private async ValueTask<bool> SaveAsync(CancellationToken cancellationToken)
    {
        lock (this._saveStateLock)
        {
            if (this._isSavingGivenUp)
            {
                this._player.Logger.LogWarning("The progress of {Player} isn't saved, because its session was given up.", this._player);
                return false;
            }

            this._runningSaves++;
        }

        try
        {
            return await this._player.PersistenceContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (this._saveStateLock)
            {
                this._runningSaves--;
            }
        }
    }

    private async ValueTask<IDisposable?> TryLockAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await this._lock.LockAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// Remembers that the current flow holds the lock.
    /// </summary>
    /// <remarks>
    /// This and <see cref="Exit"/> must not be asynchronous: the change of an <see cref="AsyncLocal{T}"/>
    /// in an asynchronous method isn't visible for its caller.
    /// </remarks>
    /// <param name="lockKey">The key which releases the lock.</param>
    private void Enter(IDisposable lockKey)
    {
        this._lockKey = lockKey;
        this._lockHeld.Value = true;
    }

    /// <summary>
    /// Releases the lock which the current flow holds.
    /// </summary>
    private void Exit()
    {
        var lockKey = this._lockKey;
        this._lockKey = null;
        this._lockHeld.Value = false;
        lockKey?.Dispose();
    }
}
