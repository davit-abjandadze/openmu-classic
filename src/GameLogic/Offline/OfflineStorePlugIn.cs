// <copyright file="OfflineStorePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Offline;

using System.ComponentModel;
using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlayerActions.Duel;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Handles the <c>/offtrade</c> chat command: the player leaves the game, and an <see cref="OfflineStorePlayer"/>
/// keeps the personal store open. The session ends when everything is sold, when the maximum duration is over,
/// or when the player logs in again (see <see cref="PlayerActions.LoginAction"/>).
/// </summary>
/// <remarks>
/// The open stores are opened again when the game server starts, see <see cref="OfflineSessionPersistence"/>.
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.OfflineStorePlugIn_Name), Description = nameof(PlugInResources.OfflineStorePlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("1F446BCE-A416-4D49-AEC2-4A1B54B37E29")]
[ChatCommandHelp(Command)]
public sealed class OfflineStorePlugIn : IChatCommandPlugIn, IPeriodicTaskPlugIn, IPartyRequestingPlugIn, ITradeRequestedPlugIn, IDuelRequestedPlugIn, IWhisperMessageReceivedPlugIn, ISupportCustomConfiguration<OfflineStoreConfiguration>, ISupportDefaultCustomConfiguration
{
    private const string Command = "/offtrade";

    private readonly OfflineSessionPersistence _persistence = new("offline-stores", true);
    private readonly DuelActions _duelActions = new();

    /// <inheritdoc />
    public OfflineStoreConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    public string Key => Command;

    /// <inheritdoc />
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    public object CreateDefaultConfig() => new OfflineStoreConfiguration();

    /// <inheritdoc />
    public async ValueTask HandleCommandAsync(Player player, string command)
    {
        if (player.Account?.LoginName is not { } loginName)
        {
            return;
        }

        if (player.ShopStorage is not { StoreOpen: true } store || !store.Items.Any())
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OfflineStoreNotOpen)).ConfigureAwait(false);
            return;
        }

        if (!player.IsAlive || !player.IsAtSafezone() || player.CurrentMiniGame is not null || player.DuelRoom is not null)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OfflineStoreOnlyInSafezone)).ConfigureAwait(false);
            return;
        }

        if (player.Party is { } party)
        {
            // Otherwise, the party would keep the place of the character, and the store would take a share of the experience.
            await party.KickMySelfAsync(player).ConfigureAwait(false);
        }

        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OfflineStoreStarted)).ConfigureAwait(false);
        if (!await player.GameContext.OfflinePlayerManager.StartAsync(player, loginName, onlyStore: true).ConfigureAwait(false))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OfflineStoreFailed)).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public ValueTask ExecuteTaskAsync(GameContext gameContext)
    {
        var configuration = this.Configuration ??= new OfflineStoreConfiguration();
        return this._persistence.ExecuteAsync(gameContext, configuration.DirectoryPath, logger => EndStoresAsync(gameContext, configuration.MaximumDuration, logger));
    }

    /// <inheritdoc />
    public void ForceStart()
    {
        // The stores are checked every second, so there's nothing to start.
    }

    /// <inheritdoc />
    public async ValueTask PartyRequestingAsync(Player requester, Player target, CancelEventArgs eventArgs)
    {
        if (target is OfflineStorePlayer)
        {
            // The settings of the MU Helper would accept it, and the store would take a share of the experience.
            eventArgs.Cancel = true;
            await ShowOwnerIsAwayAsync(requester, target).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async ValueTask TradeRequestedAsync(Player requester, Player partner)
    {
        if (partner is OfflineStorePlayer)
        {
            await ShowOwnerIsAwayAsync(requester, partner).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async ValueTask DuelRequestedAsync(Player requester, Player target)
    {
        if (target is OfflineStorePlayer)
        {
            // Without an answer, the request would occupy the duel room.
            await this._duelActions.HandleDuelResponseAsync(target, requester, false).ConfigureAwait(false);
            await ShowOwnerIsAwayAsync(requester, target).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public void WhisperMessageReceived(Player sender, Player receiver, string message, CancelEventArgs cancelEventArgs)
    {
        if (receiver is OfflineStorePlayer)
        {
            _ = ShowOwnerIsAwayAsync(sender, receiver).AsTask();
        }
    }

    private static ValueTask ShowOwnerIsAwayAsync(Player player, Player owner)
        => player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OfflineStoreOwnerIsAway), owner.Name);

    private static async ValueTask EndStoresAsync(GameContext gameContext, TimeSpan maximumDuration, ILogger logger)
    {
        foreach (var store in GetStores(gameContext))
        {
            var isTimeOver = maximumDuration > TimeSpan.Zero && DateTime.UtcNow - store.StartTimestamp >= maximumDuration;
            if ((store.IsStoreClosed || isTimeOver) && store.AccountLoginName is { } loginName)
            {
                logger.LogInformation("Offline store of {LoginName} ends. Time is over: {IsTimeOver}", loginName, isTimeOver);
                await gameContext.OfflinePlayerManager.StopAsync(loginName).ConfigureAwait(false);
            }
        }
    }

    private static List<OfflineStorePlayer> GetStores(GameContext gameContext)
        => gameContext.OfflinePlayerManager.OfflinePlayers.OfType<OfflineStorePlayer>().Where(store => store.IsStarted).ToList();
}
