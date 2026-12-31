// <copyright file="FarmReturnProcessor.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.FarmReturn;

using System.Collections.Concurrent;
using MUnique.OpenMU.GameLogic.MuHelper;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlugIns.CharacterNotifications;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.GameLogic.Views.MuHelper;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Brings characters back to their hunting grounds and lets them hunt there.
/// </summary>
/// <remarks>
/// A character whose player is in the game is warped, and its MU Helper is started as soon as the game client loaded the map.
/// A character which hunts without its game client is just put to the other place. Without a session, e.g. because it ended
/// with the death, a new one is started. It goes on with the time limit of the last one.
/// </remarks>
/// <param name="plugIn">The plugin.</param>
internal sealed class FarmReturnProcessor(FarmReturnPlugIn plugIn)
{
    /// <summary>
    /// The time after the arrival after which the MU Helper is started, so that the client got everything about its character before.
    /// </summary>
    internal static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The maximum time for the respawn after a death, and for the game client to load the map.
    /// </summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<Guid, PendingReturn> _pending = new();

    /// <summary>
    /// Determines whether the character can't leave its place, e.g. because a window is open or it's in an event.
    /// A request of another player doesn't count, because it may stay unanswered while nobody is there.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns><c>true</c>, if it's busy.</returns>
    internal static bool IsBusy(Player player)
        => (player.PlayerState.CurrentState != PlayerState.EnteredWorld
                && player.PlayerState.CurrentState != PlayerState.PartyRequest
                && player.PlayerState.CurrentState != PlayerState.TradeRequested)
            || player.IsTeleporting
            || player.CurrentMiniGame is not null
            || player.DuelRoom is { State: not DuelState.DuelRequested }
            || player.OlympiadReturn is not null;

    /// <summary>
    /// Gets the way of a character back to a hunting ground.
    /// </summary>
    /// <param name="characterId">The identifier of the character.</param>
    /// <returns>The way back; or <c>null</c>, if there is none.</returns>
    internal PendingReturn? Find(Guid characterId) => this._pending.GetValueOrDefault(characterId);

    /// <summary>
    /// Sends a character back. It replaces the previous one of the character.
    /// </summary>
    /// <param name="pending">The way back.</param>
    internal void Add(PendingReturn pending) => this._pending[pending.Character.CharacterId] = pending;

    /// <summary>
    /// Ends the way of a character without a message, e.g. because it died.
    /// </summary>
    /// <param name="characterId">The identifier of the character.</param>
    internal void Cancel(Guid characterId) => this._pending.TryRemove(characterId, out _);

    /// <summary>
    /// Does the next step for all characters of a game server.
    /// </summary>
    /// <param name="context">The game server.</param>
    /// <param name="now">The current time in UTC.</param>
    internal async ValueTask ExecuteAsync(IGameServerContext context, DateTime now)
    {
        var steps = this._pending.Values
            .Where(pending => pending.ServerId == context.Id && pending.TryBeginStep())
            .Select(pending => this.ExecuteAsync(context, pending, now))
            .ToList();
        if (steps.Count == 0)
        {
            return;
        }

        try
        {
            // A client which doesn't receive anything must not hold up the other periodic tasks.
            await Task.WhenAll(steps).WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // The step goes on, and the next one of this character waits for it.
        }
    }

    /// <summary>
    /// Determines whether the character isn't ready yet, but will be soon: it's dead, its client loads the map, or
    /// its connection got lost, so that it leaves the game.
    /// </summary>
    private static bool IsUnready(Player player)
        => player.PlayerState.CurrentState == PlayerState.Dead
            || player.PlayerState.CurrentState == PlayerState.ChangingMap
            || !player.IsAlive
            || player.CurrentMap is null
            || player.IsClientUnreachable;

    private async Task ExecuteAsync(IGameServerContext context, PendingReturn pending, DateTime now)
    {
        try
        {
            var player = FarmReturnPlugIn.FindPlayer(context, pending.Character);
            if (pending.LeftAt is not null)
            {
                await this.ArriveAsync(context, pending, player, now).ConfigureAwait(false);
            }
            else if (now >= pending.DueAt)
            {
                await this.LeaveAsync(context, pending, player, now).ConfigureAwait(false);
            }
            else if (player is { IsAlive: true, CurrentMap: { } map })
            {
                pending.WaitingPlace ??= (map.MapId.ToSigned(), player.Position);
            }
            else
            {
                // It didn't respawn yet.
            }
        }
        catch (Exception ex)
        {
            context.LoggerFactory.CreateLogger<FarmReturnProcessor>().LogError(ex, "Couldn't bring {Character} back to its hunting ground.", pending.Character.CharacterName);
            await this.FinishAsync(context, pending, new(FarmReturnResult.Failed)).ConfigureAwait(false);
        }
        finally
        {
            pending.EndStep();
        }
    }

    private async ValueTask LeaveAsync(IGameServerContext context, PendingReturn pending, Player? player, DateTime now)
    {
        if (player is null)
        {
            if (pending.EndsWithGame)
            {
                this.Remove(pending);
                return;
            }

            await this.StartSessionAsync(context, pending, now).ConfigureAwait(false);
            return;
        }

        if (IsUnready(player))
        {
            if (now - pending.DueAt >= Timeout)
            {
                await this.FinishAsync(context, pending, new(FarmReturnResult.Busy)).ConfigureAwait(false);
            }

            return;
        }

        if (pending.IsAutomatic
            && (CharactersAfterRestart.IsHunting(player)
                || (pending.WaitingPlace is { } place && place != (player.CurrentMap!.MapId.ToSigned(), player.Position))))
        {
            // Its player is there and goes on by hand.
            this.Remove(pending);
            return;
        }

        if (!pending.EvenIfHunting && CharactersAfterRestart.IsHunting(player))
        {
            await this.FinishAsync(context, pending, new(FarmReturnResult.AlreadyHunting)).ConfigureAwait(false);
        }
        else if (IsBusy(player) || player is OfflineStorePlayer)
        {
            await this.FinishAsync(context, pending, new(FarmReturnResult.Busy)).ConfigureAwait(false);
        }
        else if (player is OfflinePlayer offlinePlayer)
        {
            var answer = await this.MoveSessionAsync(offlinePlayer, pending, false).ConfigureAwait(false);
            await this.FinishAsync(context, pending, answer, player).ConfigureAwait(false);
        }
        else
        {
            await this.WarpAsync(context, pending, player, now).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Warps a character whose player is in the game. The game client has to load the map before it can hunt.
    /// </summary>
    private async ValueTask WarpAsync(IGameServerContext context, PendingReturn pending, Player player, DateTime now)
    {
        var check = await FarmPlaceRules.CheckAsync(player, pending.Place, plugIn.Settings).ConfigureAwait(false);
        if (!check.IsAccepted)
        {
            await this.FinishAsync(context, pending, check.Answer).ConfigureAwait(false);
            return;
        }

        await OlympiadLeague.CloseRequestsAsync(player).ConfigureAwait(false);
        if (!await FarmPlaceRules.MayEnterAsync(player, check).ConfigureAwait(false) || !player.TryRemoveMoney(check.WarpCosts))
        {
            await this.FinishAsync(context, pending, new(FarmReturnResult.PlaceNotAvailable)).ConfigureAwait(false);
            return;
        }

        plugIn.OnSentBack(pending.Character.CharacterId);
        pending.LeftAt = now;
        await player.MuHelper.StopAsync().ConfigureAwait(false);
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.FarmReturnOnTheWay), FarmReturnPlugIn.GetPlaceName(context, pending.Place)).ConfigureAwait(false);
        await player.WarpToAsync(check.Gate!).ConfigureAwait(false);
    }

    private async ValueTask ArriveAsync(IGameServerContext context, PendingReturn pending, Player? player, DateTime now)
    {
        if (player is null)
        {
            await this.FinishAsync(context, pending, new(FarmReturnResult.Failed)).ConfigureAwait(false);
            return;
        }

        if (IsUnready(player))
        {
            if (now - pending.LeftAt >= Timeout)
            {
                await this.FinishAsync(context, pending, new(FarmReturnResult.Failed)).ConfigureAwait(false);
            }

            return;
        }

        pending.ArrivedAt ??= now;
        if (now - pending.ArrivedAt < StartDelay)
        {
            return;
        }

        var isHunting = CharactersAfterRestart.IsHunting(player);
        if (!isHunting && player.CurrentMap?.Definition.Number == pending.Place.MapNumber && !player.IsAtSafezone())
        {
            // The client may have started it by itself before its character was in the world. Then it hunts around a wrong place.
            await player.InvokeViewPlugInAsync<IMuHelperStatusUpdatePlugIn>(p => p.StopAsync()).ConfigureAwait(false);
            isHunting = await player.MuHelper.TryStartAsync().ConfigureAwait(false);
        }

        await this.FinishAsync(context, pending, new(isHunting ? FarmReturnResult.Returned : FarmReturnResult.Failed), player).ConfigureAwait(false);
    }

    /// <summary>
    /// Lets a character hunt on without its game client, because it isn't in the game.
    /// </summary>
    private async ValueTask StartSessionAsync(IGameServerContext context, PendingReturn pending, DateTime now)
    {
        var (loginName, characterName) = (pending.Character.LoginName, pending.Character.CharacterName);
        var account = await FarmReturnPlugIn.LoadAccountAsync(context, loginName).ConfigureAwait(false);
        var answer = plugIn.CheckSavedCharacter(context, account, pending.Character, now);
        if (answer.Result != FarmReturnResult.Accepted)
        {
            await this.FinishAsync(context, pending, answer).ConfigureAwait(false);
            return;
        }

        var saved = plugIn.GetStore(context).GetAccount(loginName);
        var session = new SavedOfflineSession(loginName, characterName, saved.ClientIpAddress, DateTime.UtcNow - saved.OfflineTime);
        if (!await context.OfflinePlayerManager.RestoreAsync(context, session, false, true).ConfigureAwait(false)
            || !context.OfflinePlayerManager.TryGetPlayer(loginName, out var player)
            || player is null)
        {
            await this.FinishAsync(context, pending, new(FarmReturnResult.AccountInUse)).ConfigureAwait(false);
            return;
        }

        try
        {
            answer = await this.MoveSessionAsync(player, pending, true).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Couldn't put {Character} to its hunting ground.", characterName);
            answer = new(FarmReturnResult.Failed);
        }

        if (answer.Result != FarmReturnResult.Returned)
        {
            // It would hunt in the town.
            await context.OfflinePlayerManager.StopAsync(loginName).ConfigureAwait(false);
        }

        await this.FinishAsync(context, pending, answer, player).ConfigureAwait(false);
    }

    /// <summary>
    /// Puts a character which is in the game without its game client to the place.
    /// </summary>
    private async ValueTask<FarmReturnAnswer> MoveSessionAsync(OfflinePlayer player, PendingReturn pending, bool isStart)
    {
        // The session walks and fights by itself, but not as long as this lock is held.
        return await player.RunPersistenceExclusiveAsync(async () =>
        {
            if (IsUnready(player) || IsBusy(player))
            {
                return new FarmReturnAnswer(FarmReturnResult.Busy);
            }

            if (player.MuHelperSettings is null)
            {
                return new FarmReturnAnswer(FarmReturnResult.NoHelperSettings);
            }

            var check = await FarmPlaceRules.CheckAsync(player, pending.Place, plugIn.Settings).ConfigureAwait(false);
            if (!check.IsAccepted)
            {
                return check.Answer;
            }

            await OlympiadLeague.CloseRequestsAsync(player).ConfigureAwait(false);
            if (!await FarmPlaceRules.MayEnterAsync(player, check).ConfigureAwait(false)
                || !player.TryRemoveMoney(isStart ? check.WarpCosts + check.StartCosts : check.WarpCosts))
            {
                return new FarmReturnAnswer(FarmReturnResult.PlaceNotAvailable);
            }

            plugIn.OnSentBack(pending.Character.CharacterId);
            await player.WarpToAsync(check.Gate!).ConfigureAwait(false);
            player.HuntingOrigin = player.Position;
            return new FarmReturnAnswer(player.CurrentMap?.Definition.Number == pending.Place.MapNumber ? FarmReturnResult.Returned : FarmReturnResult.Failed);
        }).ConfigureAwait(false);
    }

    private bool Remove(PendingReturn pending)
        => this._pending.TryRemove(KeyValuePair.Create(pending.Character.CharacterId, pending));

    private async ValueTask FinishAsync(IGameServerContext context, PendingReturn pending, FarmReturnAnswer answer, Player? player = null)
    {
        if (!this.Remove(pending))
        {
            // It was replaced in the meantime, e.g. because the character died on the way.
            return;
        }

        var placeName = FarmReturnPlugIn.GetPlaceName(context, pending.Place);
        context.LoggerFactory.CreateLogger<FarmReturnProcessor>().LogInformation(
            "Return of {Character} to its hunting ground {Place}: {Result}. Automatic: {IsAutomatic}",
            pending.Character.CharacterName,
            placeName,
            answer.Result,
            pending.IsAutomatic);
        if (answer.Result == FarmReturnResult.Returned)
        {
            plugIn.OnReturned(context, player?.Account, pending);
        }

        await context.EventPublisher.GameEventAsync(new CharacterReturnedToFarmEvent(
            context.Id,
            plugIn.UtcNow,
            pending.Character.CharacterName,
            placeName,
            answer.Result,
            answer.Value,
            pending.IsAutomatic)).ConfigureAwait(false);
    }
}
