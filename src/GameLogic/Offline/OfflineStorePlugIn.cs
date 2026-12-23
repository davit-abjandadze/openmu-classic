// <copyright file="OfflineStorePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Offline;

using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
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
/// The open stores of each game server are saved to a file with every change instead of only at the shutdown,
/// so that they survive a crash, too. They are opened again when the game server starts.
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.OfflineStorePlugIn_Name), Description = nameof(PlugInResources.OfflineStorePlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("1F446BCE-A416-4D49-AEC2-4A1B54B37E29")]
[ChatCommandHelp(Command)]
public sealed class OfflineStorePlugIn : IChatCommandPlugIn, IPeriodicTaskPlugIn, IPartyRequestingPlugIn, ITradeRequestedPlugIn, IDuelRequestedPlugIn, IWhisperMessageReceivedPlugIn, ISupportCustomConfiguration<OfflineStoreConfiguration>, ISupportDefaultCustomConfiguration
{
    private const string Command = "/offtrade";

    private readonly ConditionalWeakTable<IGameContext, ContextState> _states = new();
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
    public async ValueTask ExecuteTaskAsync(GameContext gameContext)
    {
        var state = this._states.GetValue(gameContext, _ => new ContextState());

        // The task is started every second, so a slow run must not overlap with the next one.
        if (Interlocked.CompareExchange(ref state.IsRunning, 1, 0) != 0)
        {
            return;
        }

        var logger = gameContext.LoggerFactory.CreateLogger<OfflineStorePlugIn>();
        try
        {
            var configuration = this.Configuration ??= new OfflineStoreConfiguration();
            var path = string.IsNullOrWhiteSpace(configuration.DirectoryPath)
                ? null
                : Path.GetFullPath(Path.Combine(configuration.DirectoryPath, $"offline-stores-{(gameContext as IGameServerContext)?.Id ?? 0}.json"));
            if (!state.IsRestored)
            {
                state.IsRestored = true;
                if (path is not null && File.Exists(path))
                {
                    state.SavedStores = await File.ReadAllTextAsync(path).ConfigureAwait(false);
                    await RestoreStoresAsync(gameContext, state.SavedStores, logger).ConfigureAwait(false);
                }
            }

            await EndStoresAsync(gameContext, configuration.MaximumDuration, logger).ConfigureAwait(false);
            if (path is not null)
            {
                await SaveStoresAsync(gameContext, path, state).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error when checking the offline stores.");
        }
        finally
        {
            Interlocked.Exchange(ref state.IsRunning, 0);
        }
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

    private static async ValueTask RestoreStoresAsync(GameContext gameContext, string savedStores, ILogger logger)
    {
        foreach (var store in JsonSerializer.Deserialize<SavedStore[]>(savedStores) ?? [])
        {
            try
            {
                var isRestored = await gameContext.OfflinePlayerManager.RestoreStoreAsync(gameContext, store).ConfigureAwait(false);
                logger.LogInformation("Offline store of {Character} opened again after the restart: {IsRestored}", store.CharacterName, isRestored);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Couldn't open the offline store of {Character} again after the restart.", store.CharacterName);
            }
        }
    }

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

    private static async ValueTask SaveStoresAsync(GameContext gameContext, string path, ContextState state)
    {
        var stores = GetStores(gameContext)
            .Select(store => new SavedStore(store.AccountLoginName ?? string.Empty, store.SelectedCharacter?.Name ?? string.Empty, store.ClientIpAddress, store.StartTimestamp))
            .Where(store => store.LoginName.Length > 0 && store.CharacterName.Length > 0)
            .OrderBy(store => store.StartedAtUtc)
            .ThenBy(store => store.LoginName, StringComparer.Ordinal);
        var content = JsonSerializer.Serialize(stores);

        // The shutdown stops the periodic tasks before it disconnects the players. If it began in the meantime,
        // some stores may be missing here, but they should open again after the restart.
        if (content == state.SavedStores || gameContext.ArePeriodicTasksStopped)
        {
            return;
        }

        // Written to a temporary file first, so that a crash while writing doesn't destroy the last saved state.
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path + ".tmp", content).ConfigureAwait(false);
        File.Move(path + ".tmp", path, true);
        state.SavedStores = content;
    }

    private static List<OfflineStorePlayer> GetStores(GameContext gameContext)
        => gameContext.OfflinePlayerManager.OfflinePlayers.OfType<OfflineStorePlayer>().Where(store => store.IsStarted).ToList();

    /// <summary>
    /// A saved offline store.
    /// </summary>
    /// <param name="LoginName">The login name of the account.</param>
    /// <param name="CharacterName">The name of the character.</param>
    /// <param name="ClientIpAddress">The IP address of the client which started the session, see <see cref="OfflinePlayer.ClientIpAddress"/>.</param>
    /// <param name="StartedAtUtc">The time when the player left.</param>
    internal sealed record SavedStore(string LoginName, string CharacterName, string? ClientIpAddress, DateTime StartedAtUtc);

    private sealed class ContextState
    {
#pragma warning disable SA1401 // Fields should be private: used with Interlocked, which needs a field.
        public int IsRunning;
#pragma warning restore SA1401

        public bool IsRestored { get; set; }

        public string SavedStores { get; set; } = "[]";
    }
}
