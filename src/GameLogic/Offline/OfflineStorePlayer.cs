// <copyright file="OfflineStorePlayer.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Offline;

/// <summary>
/// A character which stays in the game after its player left, only to keep its personal store open.
/// See <see cref="OfflineStorePlugIn"/>.
/// </summary>
public sealed class OfflineStorePlayer : OfflinePlayer
{
    private volatile bool _isStarted;

    /// <summary>
    /// Initializes a new instance of the <see cref="OfflineStorePlayer"/> class.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    public OfflineStorePlayer(IGameContext gameContext)
        : base(gameContext)
    {
    }

    /// <summary>
    /// Gets a value indicating whether the character entered the game, which happens a moment after the session was added.
    /// </summary>
    internal bool IsStarted => this._isStarted;

    /// <summary>
    /// Gets a value indicating whether the store isn't open anymore, because everything is sold,
    /// or because the character got disconnected, e.g. by a game master.
    /// </summary>
    internal bool IsStoreClosed => this.ShopStorage is not { StoreOpen: true } || this.PlayerState.CurrentState.IsDisconnectedOrFinished();

    /// <inheritdoc />
    /// <remarks>It only stands there and sells, so it needs no intelligence.</remarks>
    protected override void StartIntelligence() => this._isStarted = true;
}
