// <copyright file="LoginAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions;

using System.Threading;
using MUnique.OpenMU.GameLogic.Views.Login;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Action to log in a player to the game.
/// </summary>
public class LoginAction
{
    /// <summary>
    /// The maximum time to wait until a dead session is saved and logged off. The client waits longer for its answer.
    /// </summary>
    private static readonly TimeSpan MaximumWaitForDeadSession = TimeSpan.FromSeconds(8);

    /// <summary>
    /// The maximum time to wait for the login server to release the account, after its other session has ended.
    /// It's needed when that session runs in another process.
    /// </summary>
    private static readonly TimeSpan MaximumWaitForRelease = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The maximum time to wait for the release when there was no session to end, e.g. because it's just logging off.
    /// </summary>
    private static readonly TimeSpan MaximumWaitForLogOff = TimeSpan.FromSeconds(1);

    private static int _templateCounter;

    private readonly LoginAttemptWarnings _loginAttemptWarnings = new();

    /// <summary>
    /// Logins the specified player.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="username">The username.</param>
    /// <param name="password">The password.</param>
    public async ValueTask LoginAsync(Player player, string username, string password)
    {
        using var loggerScope = player.Logger.BeginScope(this.GetType());

        var state = await this.AuthenticateAsync(player, username, password).ConfigureAwait(false);
        if (state is null)
        {
            return;
        }

        if (!await this.ValidateAccountStateAsync(player, state.Value).ConfigureAwait(false))
        {
            return;
        }

        var (success, account) = await this.TryEstablishSessionAsync(player, username).ConfigureAwait(false);
        if (success && account is { })
        {
            try
            {
                await this.FinishLoginAsync(player, username, account).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                player.Logger.LogError(ex, "Failed to finish login for [{Username}].", username);
                await ReleaseLoginServerRegistrationAsync(player).ConfigureAwait(false);

                await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(LoginResult.ConnectionError)).ConfigureAwait(false);
            }
        }
    }

    private static async ValueTask ReleaseLoginServerRegistrationAsync(Player player)
    {
        if (player.ReleaseLoginServerRegistration() is not { } loginName
            || player.GameContext is not IGameServerContext gameServerContext)
        {
            return;
        }

        try
        {
            await gameServerContext.LoginServer.LogOffAsync(loginName, gameServerContext.Id).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Couldn't log off [{Username}] at the login server after the failed login.", loginName);
        }
    }

    /// <summary>
    /// Reserves a place for the player on the game server, see <see cref="IGameContext.TryReserveLoginPlace"/>.
    /// </summary>
    /// <param name="player">The player which logs in. It's not logged in yet, so it isn't counted.</param>
    /// <param name="gameServerContext">The game server context.</param>
    /// <param name="username">The username.</param>
    /// <param name="replacedPlayer">The logged in player whose place the player takes over, e.g. its offline player.</param>
    /// <returns>The reservation, or <c>null</c> when the game server is full.</returns>
    /// <remarks>
    /// Only logged in players and logins in progress take a place, so connections which stay at the
    /// login screen don't.
    /// </remarks>
    private static IDisposable? TryReservePlace(Player player, IGameServerContext gameServerContext, string username, Player? replacedPlayer)
    {
        var maximumPlayers = gameServerContext.ServerConfiguration.MaximumPlayers;
        var (reservation, occupiedPlaces) = gameServerContext.TryReserveLoginPlace(maximumPlayers, replacedPlayer);
        if (reservation is not null)
        {
            return reservation;
        }

        player.Logger.LogInformation(
            "Login of [{Username}] refused, because the game server is full: {OccupiedPlaces} of {MaximumPlayers} players are logged in or logging in.",
            username,
            occupiedPlaces,
            maximumPlayers);
        return null;
    }

    /// <summary>
    /// Refuses the login, because the game server is full. The connection stays at the login screen.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The result of the session establishment.</returns>
    private static async ValueTask<(bool Success, Account? Account)> RefuseBecauseFullAsync(Player player)
    {
        await ReleaseLoginServerRegistrationAsync(player).ConfigureAwait(false);
        await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(LoginResult.ServerIsFull)).ConfigureAwait(false);
        return (false, null);
    }

    /// <summary>
    /// Takes over the registration of the account at the login server from its offline session, which holds it while
    /// it runs (see <see cref="Offline.OfflinePlayerManager.StartAsync"/>). This way, the account stays reserved for
    /// this game server until the offline session saved its progress and the account is loaded again.
    /// </summary>
    /// <param name="player">The player which logs in.</param>
    /// <param name="offlinePlayer">The offline session of the account on this game server.</param>
    /// <param name="gameServerContext">The game server context.</param>
    /// <param name="username">The username.</param>
    /// <returns><c>true</c>, if the player holds the registration of the account now.</returns>
    private static async ValueTask<bool> TryTakeOverLoginServerRegistrationAsync(Player player, Offline.OfflinePlayer offlinePlayer, IGameServerContext gameServerContext, string username)
    {
        // The session doesn't hold it when it just ended, e.g. after its character died.
        if (offlinePlayer.ReleaseLoginServerRegistration() is not { } loginName)
        {
            if (!await gameServerContext.LoginServer.TryLoginAsync(username, gameServerContext.Id).ConfigureAwait(false))
            {
                return false;
            }

            loginName = username;
        }

        // Remembered while the state change is in progress, which a disconnect waits for.
        player.SetLoginServerRegistration(loginName);
        return true;
    }

    private static async ValueTask<Player?> FindConnectedPlayerAsync(Player player, IGameServerContext gameServerContext, string username)
    {
        var players = await gameServerContext.GetPlayersAsync().ConfigureAwait(false);
        return players.FirstOrDefault(p => p != player && string.Equals(p.Account?.LoginName, username, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Ends the session of the account when its client isn't reachable anymore.
    /// </summary>
    /// <remarks>
    /// When the connection of a client freezes, the client notices it within seconds and logs in again, but the
    /// operating system of the server waits much longer. The player had to wait for that at an empty screen, because
    /// every login was refused with "already connected". A session whose client still answers is never ended here.
    /// </remarks>
    /// <param name="player">The player who logs in, whose password is already checked.</param>
    /// <param name="gameServerContext">The game server context.</param>
    /// <param name="username">The login name of the account.</param>
    /// <returns><c>true</c>, if there was such a session, and it's saved and logged off.</returns>
    private static async ValueTask<bool> TryEndDeadSessionAsync(Player player, IGameServerContext gameServerContext, string username)
    {
        var deadPlayer = await FindConnectedPlayerAsync(player, gameServerContext, username).ConfigureAwait(false);
        if (deadPlayer is not { IsClientUnreachable: true } || IsAutomaticLoginOfOtherDevice(player, deadPlayer))
        {
            return false;
        }

        player.Logger.LogInformation(
            "The account [{Username}] logs in again, and its other session didn't answer for {UnansweredFor:F1} s, so that one is ended.",
            username,
            deadPlayer.UnansweredFor.TotalSeconds);
        try
        {
            // It saves the progress before it logs off, see below.
            await deadPlayer.DisconnectUnreachableAsync("its client was unreachable when the account logged in again")
                .AsTask()
                .WaitAsync(MaximumWaitForDeadSession)
                .ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            player.Logger.LogWarning(ex, "The dead session of [{Username}] couldn't be ended in time.", username);
            return false;
        }
    }

    /// <summary>
    /// Determines whether the client logs in by itself, while the account is played on another device. Such a login
    /// never ends a session. Otherwise, a client which was offline for a while would throw out the player, who went on
    /// playing on another device meanwhile.
    /// </summary>
    private static bool IsAutomaticLoginOfOtherDevice(Player player, Player? connectedPlayer)
        => player.LoginOrigin is { IsTypedByPlayer: false } origin
            && connectedPlayer?.LoginOrigin is { } otherOrigin
            && otherOrigin.ClientId != origin.ClientId;

    /// <summary>
    /// Ends the session of the account on another device, and logs in at the login server instead of it.
    /// </summary>
    /// <param name="player">The player who logs in, whose password is already checked.</param>
    /// <param name="gameServerContext">The game server context.</param>
    /// <param name="username">The login name of the account.</param>
    /// <returns>
    /// <c>true</c>, if the account is reserved for the player now. The other session saved its progress before.
    /// </returns>
    private static async ValueTask<bool> TryTakeOverSessionAsync(Player player, IGameServerContext gameServerContext, string username)
    {
        player.Logger.LogInformation("The player logs in to [{Username}] again, so the other session of the account is ended.", username);
        bool hasEnded;
        try
        {
            hasEnded = await gameServerContext.EventPublisher.EndSessionForNewLoginAsync(username)
                .AsTask()
                .WaitAsync(MaximumWaitForDeadSession)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            player.Logger.LogWarning(ex, "The other session of [{Username}] couldn't be ended in time.", username);
            return false;
        }

        var startedAt = Environment.TickCount64;
        var maximumWait = hasEnded ? MaximumWaitForRelease : MaximumWaitForLogOff;
        while (!await gameServerContext.LoginServer.TryLoginAsync(username, gameServerContext.Id).ConfigureAwait(false))
        {
            if (Environment.TickCount64 - startedAt >= maximumWait.TotalMilliseconds)
            {
                return false;
            }

            await Task.Delay(100).ConfigureAwait(false);
        }

        return true;
    }

    private async ValueTask<AccountState?> AuthenticateAsync(Player player, string username, string password)
    {
        try
        {
            var state = await player.PersistenceContext.AuthenticateAsync(username, password).ConfigureAwait(false);
            if (state is null)
            {
                player.Logger.LogInformation("Account not found or invalid password, username: [{Username}].", username);
                await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(LoginResult.InvalidPassword)).ConfigureAwait(false);
            }

            return state;
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Login Failed.");
            await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(LoginResult.ConnectionError)).ConfigureAwait(false);
            return null;
        }
    }

    private async ValueTask<bool> ValidateAccountStateAsync(Player player, AccountState state)
    {
        if (state == AccountState.Banned)
        {
            await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(LoginResult.AccountBlocked)).ConfigureAwait(false);
            return false;
        }

        if (state == AccountState.TemporarilyBanned)
        {
            await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(LoginResult.TemporaryBlocked)).ConfigureAwait(false);
            return false;
        }

        return true;
    }

    private async ValueTask<(bool Success, Account? Account)> TryEstablishSessionAsync(Player player, string username)
    {
        // Kept until the state change of the context below is done, see IGameContext.TryReserveLoginPlace.
        IDisposable? reservedPlace = null;
        Account? refusedAccount = null;
        try
        {
            player.LoginNameInProgress = username;
            await using var context = await player.PlayerState.TryBeginAdvanceToAsync(PlayerState.Authenticated).ConfigureAwait(false);
            if (!context.Allowed)
            {
                await this.HandleAlreadyConnectedAsync(player, username).ConfigureAwait(false);
                return (false, null);
            }

            // Only a login which succeeds changes the state. Otherwise, the player would count as logged in without
            // an account, also after an exception, and couldn't try it again.
            context.Allowed = false;

            if (player.GameContext is not IGameServerContext gameServerContext)
            {
                return (false, null);
            }

            if (player.GameContext.OfflinePlayerManager.TryGetPlayer(username, out var offlinePlayer))
            {
                // The player takes over the place of its offline player. It needs a free place only when the
                // offline player isn't logged in anymore, e.g. because its session ended in the meantime.
                // The place is reserved before the offline session gets stopped, so it's kept when it fails.
                reservedPlace = TryReservePlace(player, gameServerContext, username, offlinePlayer);
                if (reservedPlace is null)
                {
                    return await RefuseBecauseFullAsync(player).ConfigureAwait(false);
                }

                // Checked before the offline session is stopped, so that it keeps running when the account is rejected.
                if (offlinePlayer!.Account is { } runningAccount
                    && !await this.CheckJoinRequirementsAsync(player, runningAccount, gameServerContext).ConfigureAwait(false))
                {
                    return (false, null);
                }

                if (!offlinePlayer.IsTemplatePlayer
                    && !await TryTakeOverLoginServerRegistrationAsync(player, offlinePlayer, gameServerContext, username).ConfigureAwait(false))
                {
                    await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(LoginResult.AccountAlreadyConnected)).ConfigureAwait(false);
                    await this.NotifyAlreadyLoggedInAsync(player, gameServerContext, username, LoginResult.AccountAlreadyConnected).ConfigureAwait(false);
                    return (false, null);
                }

                var offlineAccount = await this.HandleOfflineSessionHandoverAsync(player, username).ConfigureAwait(false);
                if (offlineAccount is null)
                {
                    await ReleaseLoginServerRegistrationAsync(player).ConfigureAwait(false);
                    return (false, null);
                }

                context.Allowed = true;
                return (true, offlineAccount);
            }

            // The account is reserved at the login server BEFORE it's loaded. The old session of an
            // account saves its progress and only then logs off (see Player.DisconnectAsync), so a
            // reservation which succeeds guarantees that the load below sees that save. Loading first
            // let a quick reconnect (the client resumes about 2 seconds after a lost connection) load
            // the account while the old session was still saving, and reserve it right after the old
            // session logged off: two diverging copies of the character, and the database ended up
            // with both of them - duplicated items, and items on top of each other.
            var reserved = await gameServerContext.LoginServer.TryLoginAsync(username, gameServerContext.Id).ConfigureAwait(false);
            if (!reserved && await TryEndDeadSessionAsync(player, gameServerContext, username).ConfigureAwait(false))
            {
                reserved = await gameServerContext.LoginServer.TryLoginAsync(username, gameServerContext.Id).ConfigureAwait(false);
            }

            if (!reserved && player.LoginOrigin is { IsTypedByPlayer: true })
            {
                // Everything which could refuse the login is checked before, so that the other session goes on then.
                var otherPlayer = await FindConnectedPlayerAsync(player, gameServerContext, username).ConfigureAwait(false);
                reservedPlace = TryReservePlace(player, gameServerContext, username, otherPlayer);
                if (reservedPlace is null)
                {
                    return await RefuseBecauseFullAsync(player).ConfigureAwait(false);
                }

                if (!await this.CheckJoinRequirementsBeforeTakeoverAsync(player, username, gameServerContext).ConfigureAwait(false))
                {
                    return (false, null);
                }

                reserved = await TryTakeOverSessionAsync(player, gameServerContext, username).ConfigureAwait(false);
                if (reserved && otherPlayer?.LoginOrigin?.ClientId != player.LoginOrigin.ClientId)
                {
                    await this.NotifyTakenOverAsync(gameServerContext, username).ConfigureAwait(false);
                }
            }

            if (reserved)
            {
                // Remembered while the state change is in progress, which a disconnect waits for.
                // Set before the load, so that every failure below releases it exactly once.
                player.SetLoginServerRegistration(username);

                // A full game server refuses the login before the account gets loaded. When the account
                // couldn't be reserved, it's loaded first, so that an account which is logged in
                // somewhere else is still reported as such (unless it's a template account).
                reservedPlace ??= TryReservePlace(player, gameServerContext, username, null);
                if (reservedPlace is null)
                {
                    return await RefuseBecauseFullAsync(player).ConfigureAwait(false);
                }
            }

            var loadedAccount = await player.PersistenceContext.GetAccountByLoginNameAsync(username).ConfigureAwait(false);
            refusedAccount = loadedAccount;
            if (loadedAccount is null)
            {
                await ReleaseLoginServerRegistrationAsync(player).ConfigureAwait(false);
                player.Logger.LogError("Failed to load account {Username} after authentication.", username);
                await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(LoginResult.ConnectionError)).ConfigureAwait(false);
                return (false, null);
            }

            if (!await this.CheckJoinRequirementsAsync(player, loadedAccount, gameServerContext).ConfigureAwait(false))
            {
                await ReleaseLoginServerRegistrationAsync(player).ConfigureAwait(false);
                return (false, null);
            }

            if (loadedAccount.IsTemplate)
            {
                // Template accounts may be logged in several times at once, so they never hold the reservation.
                await ReleaseLoginServerRegistrationAsync(player).ConfigureAwait(false);
            }

            if (!reserved && !loadedAccount.IsTemplate)
            {
                if (IsAutomaticLoginOfOtherDevice(player, await FindConnectedPlayerAsync(player, gameServerContext, username).ConfigureAwait(false)))
                {
                    // The client would try "already connected" again and again.
                    await player.InvokeViewPlugInAsync<IShowAccountUsedElsewherePlugIn>(p => p.ShowLoginRefusedAsync()).ConfigureAwait(false);
                }
                else
                {
                    await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(LoginResult.AccountAlreadyConnected)).ConfigureAwait(false);
                }

                await this.NotifyAlreadyLoggedInAsync(player, gameServerContext, username, LoginResult.AccountAlreadyConnected).ConfigureAwait(false);
                return (false, null);
            }

            reservedPlace ??= TryReservePlace(player, gameServerContext, username, null);
            if (reservedPlace is null)
            {
                return await RefuseBecauseFullAsync(player).ConfigureAwait(false);
            }

            refusedAccount = null;
            context.Allowed = true;
            return (true, loadedAccount);
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Unexpected error during login through login server.");
            await ReleaseLoginServerRegistrationAsync(player).ConfigureAwait(false);
            await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(LoginResult.ConnectionError)).ConfigureAwait(false);
            return (false, null);
        }
        finally
        {
            // After the state change: the context is disposed when the try block is left.
            reservedPlace?.Dispose();
            player.LoginNameInProgress = null;
            if (refusedAccount is not null)
            {
                // The connection stays at the login screen, and the next login uses the same persistence context.
                // If the account stayed in there, a later login to it would continue with the state of now, although
                // its other session went on. And after the login to another account, the player couldn't pick up
                // anything which the owner of the refused account drops, because the item would be known already.
                player.PersistenceContext.Detach(refusedAccount);
            }
        }
    }

    /// <summary>
    /// Checks if the account fulfills the <see cref="IGameServerContext.JoinRequirements"/> of the game server,
    /// and shows the login result to the player if it doesn't.
    /// </summary>
    /// <remarks>
    /// Game masters can join every game server, so that they can look after the players.
    /// </remarks>
    /// <returns><c>true</c>, if the account may join the game server.</returns>
    private async ValueTask<bool> CheckJoinRequirementsAsync(Player player, Account account, IGameServerContext gameServerContext)
    {
        if (account.State is AccountState.GameMaster or AccountState.GameMasterInvisible)
        {
            return true;
        }

        if (account.GetFirstUnfulfilledRequirement(gameServerContext.JoinRequirements, DateTime.UtcNow) is not { } requirement)
        {
            return true;
        }

        player.Logger.LogInformation("Account {Username} doesn't fulfill the join requirement [{Requirement}] of game server {ServerId}.", account.LoginName, requirement, gameServerContext.Id);

        // When the account has an expired grant of the attribute, its subscription is over.
        // Without any grant of the attribute, the account never had a subscription.
        var result = account.AttributeGrants?.Any(grant => grant.Attribute == requirement.Attribute) is true
            ? LoginResult.SubscriptionTermOver
            : LoginResult.NoChargeInfo;
        await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(result)).ConfigureAwait(false);
        return false;
    }

    /// <summary>
    /// Checks the <see cref="IGameServerContext.JoinRequirements"/> before the other session of the account is ended.
    /// </summary>
    private async ValueTask<bool> CheckJoinRequirementsBeforeTakeoverAsync(Player player, string username, IGameServerContext gameServerContext)
    {
        if (!gameServerContext.JoinRequirements.Any()
            || await player.PersistenceContext.GetAccountByLoginNameAsync(username).ConfigureAwait(false) is not { } account)
        {
            return true;
        }

        try
        {
            return await this.CheckJoinRequirementsAsync(player, account, gameServerContext).ConfigureAwait(false);
        }
        finally
        {
            // It's loaded again after the other session saved its progress.
            player.PersistenceContext.Detach(account);
        }
    }

    private async ValueTask NotifyTakenOverAsync(IGameServerContext gameServerContext, string username)
    {
        if (this._loginAttemptWarnings.TryStart(username, DateTime.UtcNow))
        {
            await gameServerContext.EventPublisher.GameEventAsync(new AccountTakenOverEvent(gameServerContext.Id, DateTime.UtcNow, username)).ConfigureAwait(false);
        }
    }

    private async ValueTask<Account?> HandleOfflineSessionHandoverAsync(Player player, string username)
    {
        player.Logger.LogInformation("Account {Username} has an active offline session. Stopping it and reloading account data.", username);

        try
        {
            await player.GameContext.OfflinePlayerManager.StopAsync(username).ConfigureAwait(false);
            var account = await player.PersistenceContext.GetAccountByLoginNameAsync(username).ConfigureAwait(false);
            if (account is null)
            {
                player.Logger.LogError("Failed to reload account {Username} after stopping offline session.", username);
                await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(LoginResult.ConnectionError)).ConfigureAwait(false);
            }

            return account;
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Failed to reload account {Username} after stopping offline session.", username);
            await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(LoginResult.ConnectionError)).ConfigureAwait(false);
            return null;
        }
    }

    private async ValueTask HandleAlreadyConnectedAsync(Player player, string username)
    {
        var result = player.LoginResultOverride ?? LoginResult.AccountAlreadyConnected;
        player.LoginResultOverride = null;
        await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(result)).ConfigureAwait(false);
        if (player.GameContext is IGameServerContext gameServerContext)
        {
            await this.NotifyAlreadyLoggedInAsync(player, gameServerContext, username, result).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Notifies the game servers and external systems, that somebody tried to log into an account which is already logged in, at most once a minute per account.
    /// </summary>
    private async ValueTask NotifyAlreadyLoggedInAsync(Player player, IGameServerContext gameServerContext, string username, LoginResult result)
    {
        var connectedPlayer = await FindConnectedPlayerAsync(player, gameServerContext, username).ConfigureAwait(false);
        player.Logger.LogInformation(
            "Login of [{Username}] refused with {Result}. The session of the account: state={State}, unansweredFor={UnansweredFor:F1} s",
            username,
            result,
            connectedPlayer?.PlayerState.CurrentState.Name ?? "not on this game server",
            connectedPlayer?.UnansweredFor.TotalSeconds ?? 0);
        if (!this._loginAttemptWarnings.TryStart(username, DateTime.UtcNow))
        {
            return;
        }

        await gameServerContext.EventPublisher.PlayerAlreadyLoggedInAsync(gameServerContext.Id, username).ConfigureAwait(false);
        await gameServerContext.EventPublisher.GameEventAsync(new AccountLoginBlockedEvent(gameServerContext.Id, DateTime.UtcNow, username)).ConfigureAwait(false);
    }

    private async ValueTask FinishLoginAsync(Player player, string username, Account account)
    {
        await player.SetAccountAsync(account).ConfigureAwait(false);
        player.Logger.LogDebug("Login successful, username: [{Username}].", username);

        if (player.IsTemplatePlayer)
        {
            foreach (var character in account.Characters)
            {
                var counter = Interlocked.Increment(ref _templateCounter);
                character.Name = $"_{counter}";
            }
        }

        await player.InvokeViewPlugInAsync<IShowLoginResultPlugIn>(p => p.ShowLoginResultAsync(LoginResult.Ok)).ConfigureAwait(false);
    }
}