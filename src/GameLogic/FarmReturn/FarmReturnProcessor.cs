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
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Brings characters back to their hunting grounds and lets them hunt there.
/// </summary>
/// <remarks>
/// It works like following a member of the party: when the place can't be reached on foot, the character is warped to its map
/// first. Then it walks to the place, and hunts as soon as it's there. The game client lets the character walk when its player
/// is in the game; otherwise, the session without the game client does it. Without a session, e.g. because it ended with the
/// death, a new one is started. It goes on with the time limit of the last one.
/// </remarks>
/// <param name="plugIn">The plugin.</param>
internal sealed class FarmReturnProcessor(FarmReturnPlugIn plugIn)
{
    /// <summary>
    /// The maximum distance of a character which stands next to the place.
    /// </summary>
    private const int MaximumArrivalDistance = 5;

    /// <summary>
    /// The time on the map after which the game client gets something to do, so that it got everything about its character before.
    /// </summary>
    internal static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The maximum time for the respawn after a death, and for the game client to load the map.
    /// </summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The maximum time for the walk. The longest ways take about two minutes.
    /// </summary>
    internal static readonly TimeSpan WalkTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The time without any movement after which the walk is over.
    /// </summary>
    internal static readonly TimeSpan MaximumStandstill = TimeSpan.FromSeconds(15);

    /// <summary>
    /// The time without any movement after which a character next to the place is there. Somebody else may stand on it.
    /// </summary>
    private static readonly TimeSpan ArrivalStandstill = TimeSpan.FromSeconds(3);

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
    /// <returns>The way which ended; or <c>null</c>, if there was none.</returns>
    internal PendingReturn? Cancel(Guid characterId) => this._pending.TryRemove(characterId, out var pending) ? pending : null;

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

    private static bool IsAtPlace(Player player, PendingReturn pending, DateTime now)
    {
        var place = new Point(pending.Place.X, pending.Place.Y);
        return player.Position == place
            || (player is not OfflinePlayer
                && player.Position.EuclideanDistanceTo(place) <= MaximumArrivalDistance
                && pending.Walk is { HasMoved: true } walk
                && walk.GetStandstill(now) >= ArrivalStandstill);
    }

    /// <summary>
    /// Lets the game client walk the character to the place. A character without a game client got its way already.
    /// </summary>
    private static async ValueTask StartWalkAsync(Player player, PendingReturn pending)
    {
        if (player is OfflinePlayer)
        {
            return;
        }

        // The client may have started it by itself before its character was in the world, and then it doesn't walk.
        await player.InvokeViewPlugInAsync<IMuHelperStatusUpdatePlugIn>(p => p.StopAsync()).ConfigureAwait(false);
        await player.InvokeViewPlugInAsync<IAutoWalkPlugIn>(p => p.WalkToAsync(pending.Place.MapNumber.ToUnsigned(), new Point(pending.Place.X, pending.Place.Y))).ConfigureAwait(false);
    }

    private static async ValueTask<bool> StartHuntingAsync(Player player)
    {
        if (CharactersAfterRestart.IsHunting(player))
        {
            return true;
        }

        if (player.IsAtSafezone())
        {
            return false;
        }

        await player.InvokeViewPlugInAsync<IMuHelperStatusUpdatePlugIn>(p => p.StopAsync()).ConfigureAwait(false);
        return await player.MuHelper.TryStartAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Puts a character to the place, because it didn't walk there.
    /// </summary>
    private static async ValueTask PutThereAsync(Player player, PendingReturn pending)
    {
        pending.Walk = null;
        pending.IsPutThere = true;
        pending.ArrivedAt = null;
        var gate = new ExitGate
        {
            Map = player.CurrentMap!.Definition,
            X1 = pending.Place.X,
            X2 = pending.Place.X,
            Y1 = pending.Place.Y,
            Y2 = pending.Place.Y,
        };
        if (player is OfflinePlayer offlinePlayer)
        {
            await offlinePlayer.RunPersistenceExclusiveAsync(async () =>
            {
                await offlinePlayer.WarpToAsync(gate).ConfigureAwait(false);
                offlinePlayer.WayToHuntingGround = null;
                offlinePlayer.HuntingOrigin = offlinePlayer.Position;
            }).ConfigureAwait(false);
        }
        else
        {
            await player.WarpToAsync(gate).ConfigureAwait(false);
        }
    }

    private async Task ExecuteAsync(IGameServerContext context, PendingReturn pending, DateTime now)
    {
        try
        {
            var player = FarmReturnPlugIn.FindPlayer(context, pending.Character);
            if (pending.LeftAt is not null)
            {
                await this.GoOnAsync(context, pending, player, now).ConfigureAwait(false);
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
            var answer = await this.SendSessionAsync(offlinePlayer, pending, now).ConfigureAwait(false);
            if (answer.Result != FarmReturnResult.Accepted)
            {
                await this.FinishAsync(context, pending, answer).ConfigureAwait(false);
            }
        }
        else
        {
            await this.SendPlayerAsync(context, pending, player, now).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Sends a character whose player is in the game. If it's warped, the game client has to load the map before it can walk.
    /// </summary>
    private async ValueTask SendPlayerAsync(IGameServerContext context, PendingReturn pending, Player player, DateTime now)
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
        if (check.WarpGate is { } warpGate)
        {
            await player.WarpToAsync(warpGate).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Goes on with a character which left already, until it hunts at the place.
    /// </summary>
    private async ValueTask GoOnAsync(IGameServerContext context, PendingReturn pending, Player? player, DateTime now)
    {
        if (player is null)
        {
            await this.FinishAsync(context, pending, new(FarmReturnResult.Failed)).ConfigureAwait(false);
            return;
        }

        if (IsUnready(player))
        {
            pending.UnreadySince ??= now;
            if (now - pending.UnreadySince >= Timeout)
            {
                await this.FinishAsync(context, pending, new(FarmReturnResult.Failed), player).ConfigureAwait(false);
            }

            return;
        }

        pending.UnreadySince = null;
        pending.ArrivedAt ??= now;
        if (player is not OfflinePlayer && now - pending.ArrivedAt < StartDelay)
        {
            return;
        }

        if (player.CurrentMap!.MapId.ToSigned() != pending.Place.MapNumber)
        {
            // Its player left the map in the meantime.
            await this.FinishAsync(context, pending, new(FarmReturnResult.StoppedOnTheWay), player).ConfigureAwait(false);
            return;
        }

        if (pending.Walk is null && !pending.IsPutThere)
        {
            pending.Walk = new FarmReturnWalk(now, player.Position);
            await StartWalkAsync(player, pending).ConfigureAwait(false);
        }

        pending.Walk?.Update(player.Position, now);
        if (IsAtPlace(player, pending, now))
        {
            var isHunting = player is OfflinePlayer || await StartHuntingAsync(player).ConfigureAwait(false);
            await this.FinishAsync(context, pending, new(isHunting ? FarmReturnResult.Returned : FarmReturnResult.Failed), player).ConfigureAwait(false);
        }
        else if (pending.Walk is not { } walk)
        {
            // It was put there, but it isn't there.
            await this.FinishAsync(context, pending, new(FarmReturnResult.Failed), player).ConfigureAwait(false);
        }
        else if (player is not OfflinePlayer && CharactersAfterRestart.IsHunting(player))
        {
            // Its player prefers another place.
            await this.FinishAsync(context, pending, new(FarmReturnResult.StoppedOnTheWay), player).ConfigureAwait(false);
        }
        else if (walk.GetStandstill(now) < MaximumStandstill && walk.GetDuration(now) < WalkTimeout)
        {
            // It's still walking.
        }
        else if (player is OfflinePlayer || !walk.HasMoved)
        {
            // An older game client doesn't know that it should walk.
            await PutThereAsync(player, pending).ConfigureAwait(false);
        }
        else
        {
            // Its player moves it by hand, or something is in the way.
            await this.FinishAsync(context, pending, new(FarmReturnResult.StoppedOnTheWay), player).ConfigureAwait(false);
        }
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

        pending.IsNewSession = true;
        try
        {
            answer = await this.SendSessionAsync(player, pending, now).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Couldn't send {Character} to its hunting ground.", characterName);
            answer = new(FarmReturnResult.Failed);
        }

        if (answer.Result != FarmReturnResult.Accepted)
        {
            await this.FinishAsync(context, pending, answer, player).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Sends a character which is in the game without its game client. It walks by itself.
    /// </summary>
    private async ValueTask<FarmReturnAnswer> SendSessionAsync(OfflinePlayer player, PendingReturn pending, DateTime now)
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
                || !player.TryRemoveMoney(pending.IsNewSession ? check.WarpCosts + check.StartCosts : check.WarpCosts))
            {
                return new FarmReturnAnswer(FarmReturnResult.PlaceNotAvailable);
            }

            plugIn.OnSentBack(pending.Character.CharacterId);
            if (check.WarpGate is { } warpGate)
            {
                await player.WarpToAsync(warpGate).ConfigureAwait(false);
            }

            // It's also the place where it goes on after a restart of the server.
            player.HuntingOrigin = check.Way!.Start;
            player.WayToHuntingGround = check.Way;
            pending.LeftAt = now;
            return check.Answer;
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

        if (answer.Result != FarmReturnResult.Returned && player is OfflinePlayer offlinePlayer)
        {
            offlinePlayer.WayToHuntingGround = null;
            offlinePlayer.HuntingOrigin = offlinePlayer.Position;
            if (pending.IsNewSession)
            {
                // It would hunt in the town.
                await context.OfflinePlayerManager.StopAsync(pending.Character.LoginName).ConfigureAwait(false);
            }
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
