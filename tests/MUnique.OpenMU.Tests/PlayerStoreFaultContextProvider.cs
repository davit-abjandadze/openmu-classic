// <copyright file="PlayerStoreFaultContextProvider.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Collections;
using System.Reflection;
using System.Threading;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence;

/// <summary>
/// The kind of failure when the items of a purchase or trade are saved.
/// </summary>
internal enum TradeSaveFault
{
    /// <summary>It's saved.</summary>
    None,

    /// <summary>Nothing is saved, and an exception is thrown.</summary>
    ThrowsBeforeSaving,

    /// <summary>Nothing is saved, and the result says so.</summary>
    ReturnsFalse,

    /// <summary>It's saved, but the connection is lost before the answer arrives.</summary>
    ThrowsAfterSaving,
}

/// <summary>
/// A persistence context provider for tests, whose trade contexts fail to save on demand.
/// </summary>
/// <param name="provider">The provider which does the work.</param>
internal sealed class PlayerStoreFaultContextProvider(IPersistenceContextProvider provider) : IPersistenceContextProvider
{
    /// <summary>
    /// Gets or sets the kind of failure of the trade contexts.
    /// </summary>
    public TradeSaveFault Fault { get; set; }

    /// <summary>
    /// Gets or sets an action which runs right before a trade context saves.
    /// </summary>
    public Func<Task>? BeforeSave { get; set; }

    /// <summary>
    /// Gets or sets an action which runs right before the context of a player saves.
    /// </summary>
    public Action? BeforePlayerSave { get; set; }

    /// <summary>
    /// Gets or sets the kind of failure when items are moved on the global market.
    /// </summary>
    public TradeSaveFault MarketFault { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it can't be checked where an item is.
    /// </summary>
    public bool IsItemSearchFailing { get; set; }

    /// <summary>
    /// Gets the contexts of the players which can't be saved.
    /// </summary>
    public HashSet<IContext> UnsaveablePlayers { get; } = new(ReferenceEqualityComparer.Instance);

    /// <inheritdoc />
    public IRepositoryProvider RepositoryProvider => provider.RepositoryProvider;

    /// <inheritdoc />
    public IContext CreateNewContext() => provider.CreateNewContext();

    /// <inheritdoc />
    public IContext CreateNewContext(GameConfiguration gameConfiguration) => provider.CreateNewContext(gameConfiguration);

    /// <inheritdoc />
    public IConfigurationContext CreateNewConfigurationContext() => provider.CreateNewConfigurationContext();

    /// <inheritdoc />
    public IContext CreateNewTradeContext() => new TradeContext(this, provider.CreateNewTradeContext());

    /// <inheritdoc />
    public IPlayerContext CreateNewPlayerContext(GameConfiguration gameConfiguration)
        => PlayerContext.Create(this, provider.CreateNewPlayerContext(gameConfiguration));

    /// <inheritdoc />
    public IFriendServerContext CreateNewFriendServerContext() => provider.CreateNewFriendServerContext();

    /// <inheritdoc />
    public IGuildServerContext CreateNewGuildContext() => provider.CreateNewGuildContext();

    /// <inheritdoc />
    public IContext CreateNewTypedContext(Type editType, bool useCache, GameConfiguration? gameConfiguration = null)
        => provider.CreateNewTypedContext(editType, useCache, gameConfiguration);

    /// <summary>
    /// The context of a player, which fails to save on demand.
    /// </summary>
    internal class PlayerContext : DispatchProxy
    {
        private PlayerStoreFaultContextProvider _owner = null!;
        private IPlayerContext _context = null!;

        /// <summary>
        /// Creates the context.
        /// </summary>
        /// <param name="owner">The owner.</param>
        /// <param name="context">The context which does the work.</param>
        /// <returns>The created context.</returns>
        public static IPlayerContext Create(PlayerStoreFaultContextProvider owner, IPlayerContext context)
        {
            var result = DispatchProxy.Create<IPlayerContext, PlayerContext>();
            var proxy = (PlayerContext)(object)result;
            proxy._owner = owner;
            proxy._context = context;
            return result;
        }

        /// <inheritdoc />
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod!.Name == nameof(IContext.SaveChangesAsync) && this._owner.UnsaveablePlayers.Contains((IContext)(object)this))
            {
                throw new InvalidOperationException("The test lets the save of the player fail.");
            }

            if (targetMethod.Name == nameof(IContext.SaveChangesAsync))
            {
                this._owner.BeforePlayerSave?.Invoke();
            }

            if (targetMethod.Name == nameof(IPlayerContext.IsItemInStorageAsync) && this._owner.IsItemSearchFailing)
            {
                throw new InvalidOperationException("The test lets the search of the item fail.");
            }

            if (targetMethod.Name is nameof(IPlayerContext.TryAddMarketListingAsync) or nameof(IPlayerContext.TryBuyMarketItemAsync) or nameof(IPlayerContext.TryTakeMarketItemsAsync))
            {
                return this.MoveMarketItemsAsync(() => (ValueTask<bool>)targetMethod.Invoke(this._context, BindingFlags.DoNotWrapExceptions, null, args, null)!);
            }

            return targetMethod.Invoke(this._context, BindingFlags.DoNotWrapExceptions, null, args, null);
        }

        private async ValueTask<bool> MoveMarketItemsAsync(Func<ValueTask<bool>> move)
        {
            switch (this._owner.MarketFault)
            {
                case TradeSaveFault.ThrowsBeforeSaving:
                    throw new InvalidOperationException("The test lets the move fail.");
                case TradeSaveFault.ReturnsFalse:
                    return false;
                case TradeSaveFault.ThrowsAfterSaving:
                    await move().ConfigureAwait(false);
                    throw new InvalidOperationException("The test loses the connection after the move.");
                default:
                    return await move().ConfigureAwait(false);
            }
        }
    }

    private sealed class TradeContext(PlayerStoreFaultContextProvider owner, IContext context) : IContext
    {
        public bool HasChanges => context.HasChanges;

        public async ValueTask<bool> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (owner.BeforeSave is { } beforeSave)
            {
                await beforeSave().ConfigureAwait(false);
            }

            switch (owner.Fault)
            {
                case TradeSaveFault.ThrowsBeforeSaving:
                    throw new InvalidOperationException("The test lets the save fail.");
                case TradeSaveFault.ReturnsFalse:
                    return false;
                case TradeSaveFault.ThrowsAfterSaving:
                    await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    throw new InvalidOperationException("The test loses the connection after the save.");
                default:
                    return await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        public IDisposable SuspendChangeNotifications() => context.SuspendChangeNotifications();

        public bool Detach(object item) => context.Detach(item);

        public void Attach(object item) => context.Attach(item);

        public void AttachWithoutParent(object item) => context.AttachWithoutParent(item);

        public T CreateNew<T>(params object?[] args)
            where T : class
            => context.CreateNew<T>(args);

        public object CreateNew(Type type, params object?[] args) => context.CreateNew(type, args);

        public ValueTask<bool> DeleteAsync<T>(T obj)
            where T : class
            => context.DeleteAsync(obj);

        public Task<T?> GetByIdAsync<T>(Guid id, CancellationToken cancellationToken = default)
            where T : class
            => context.GetByIdAsync<T>(id, cancellationToken);

        public Task<object?> GetByIdAsync(Guid id, Type type, CancellationToken cancellationToken = default)
            => context.GetByIdAsync(id, type, cancellationToken);

        public ValueTask<IEnumerable<T>> GetAsync<T>(CancellationToken cancellationToken = default)
            where T : class
            => context.GetAsync<T>(cancellationToken);

        public ValueTask<IEnumerable> GetAsync(Type type, CancellationToken cancellationToken = default)
            => context.GetAsync(type, cancellationToken);

        public bool IsSupporting(Type type) => context.IsSupporting(type);

        public void Dispose() => context.Dispose();
    }
}
