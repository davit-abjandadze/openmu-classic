// <copyright file="OlympiadLeague.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Threading;
using MUnique.OpenMU.GameLogic.Legend;
using MUnique.OpenMU.GameLogic.PlayerActions.Chat;
using MUnique.OpenMU.GameLogic.PlayerActions.Duel;
using MUnique.OpenMU.GameLogic.PlayerActions.Party;
using MUnique.OpenMU.GameLogic.PlayerActions.Trade;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.Character;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using Nito.AsyncEx;
using static MUnique.OpenMU.GameLogic.PvP.OlympiadSeason;

/// <summary>
/// Coordinates the queues, standings and weekly handover on one server.
/// </summary>
/// <param name="game">The game server.</param>
/// <param name="rules">The configured event rules.</param>
/// <param name="clock">The clock used for registration and title expiration.</param>
internal sealed class OlympiadLeague(IGameContext game, OlympiadConfiguration rules, TimeProvider clock)
{
    /// <summary>The time in which an announcement is made up for, so that a server which starts later doesn't repeat an old one.</summary>
    private static readonly TimeSpan AnnouncementTolerance = TimeSpan.FromSeconds(30);

    /// <summary>The time between two draws when a match couldn't start, so that the same players don't get the same refusal every second.</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(10);

    private static readonly HeroAuraDefinition HeroAura = new();
    private readonly AsyncLock _gate = new();
    private readonly AsyncLock _shop = new();
    private readonly List<Ticket> _queue = [];
    private readonly AsyncLock _displayGate = new();
    private DateTimeOffset _nextDraw;
    private DateTime _nextDisplayCheck;
    private DateTime _nextSavedCheck;
    private long _announcedTicks;
    private readonly HashSet<Guid> _statueMaps = [];
    private Standing[]? _displayedHeroes;
    private volatile Term? _term;

    /// <summary>
    /// Gets or sets the rules applied to this league.
    /// An edited configuration replaces them without losing the queue or the titles.
    /// </summary>
    internal OlympiadConfiguration Rules { get; set; } = rules;

    /// <summary>Gets the rewards of the title holders.</summary>
    internal OlympiadRewards Rewards { get; } = OlympiadRewards.Get(rules);

    private DateTime LocalNow => clock.GetUtcNow().UtcDateTime + this.Rules.UtcOffset;

    private ILogger Logger => game.LoggerFactory.CreateLogger<OlympiadLeague>();

    private bool IsHost => game is not IGameServerContext server || server.Id == this.Rules.HostServerId;

    /// <summary>Checks the character identity and the current title period.</summary>
    /// <param name="player">The player.</param>
    internal bool IsHero(Player player)
        => this._term is { } term && term.Season.Monday == StartOfWeek(this.LocalNow)
            && player.SelectedCharacter is { } character && this.HasTitle(term, character.Id, true);

    /// <summary>Checks eligibility for EXP and weekly items, excluding test appointments.</summary>
    /// <param name="player">The player.</param>
    internal bool HasHeroBenefits(Player player)
        => this._term is { } term && term.Season.Monday == StartOfWeek(this.LocalNow)
            && player.SelectedCharacter is { } character && this.HasTitle(term, character.Id, false);

    /// <summary>Shows the current holder without caching a character on the statue.</summary>
    /// <param name="player">The visitor.</param>
    /// <param name="statue">The selected memorial.</param>
    internal async ValueTask InspectAsync(Player player, OlympiadStatue statue)
    {
        await this.EnsureWeekAsync().ConfigureAwait(false);
        var name = statue.Family.Name.GetTranslation(player.Culture);
        if (this._term!.Heroes.FirstOrDefault(h => h.Player.ClassNumber == statue.Family.Number) is { } hero)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyHero), name, hero.Player.Name, hero.Points).ConfigureAwait(false);
        }
        else
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyVacant), name).ConfigureAwait(false);
        }
    }

    /// <summary>Synchronizes the aura and the rewards of the title on entry and title changes.</summary>
    /// <param name="player">The character being displayed.</param>
    internal async ValueTask SettleAsync(Player player)
    {
        // A Hero and a Legend have the same effect, so the one which ends has to be removed before the other one is added.
        if (this.IsHero(player))
        {
            await LegendPlugIn.RefreshAuraAsync(player).ConfigureAwait(false);
            await this.UpdateAuraAsync(player).ConfigureAwait(false);
        }
        else
        {
            await this.UpdateAuraAsync(player).ConfigureAwait(false);
            await LegendPlugIn.RefreshAuraAsync(player).ConfigureAwait(false);
        }

        try
        {
            await this.EnsureWeekAsync().ConfigureAwait(false);
            if (this._term is { } term && term.Season.Monday == StartOfWeek(this.LocalNow))
            {
                await this.Rewards.SettleAsync(player, term.Season.Monday, this.HasHeroBenefits(player), this.Rules).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            // A failed reward must not break entering the map. It's retried on the next map change.
            game.LoggerFactory.CreateLogger<OlympiadLeague>().LogError(ex, "Unable to settle the Olympiad rewards of {Player}.", player);
        }
    }

    /// <summary>Synchronizes the visible, attribute-free effect on entry and title changes.</summary>
    /// <param name="player">The character being displayed.</param>
    internal async ValueTask UpdateAuraAsync(Player player)
    {
        var active = this.IsHero(player);
        if (player.MagicEffectList.TryGetEffect(HeroAura.Number, out var existing))
        {
            if (existing.Definition != HeroAura || (active && existing.TimeLeft > TimeSpan.FromSeconds(1)))
            {
                return;
            }

            await existing.DisposeAsync().ConfigureAwait(false);
        }

        if (active && !game.Configuration.MagicEffects.Any(e => e.Number == HeroAura.Number))
        {
            var expires = this._term!.Season.Monday.AddDays(7).ToDateTime(TimeOnly.MinValue);
            var remaining = expires - this.LocalNow;
            if (remaining > TimeSpan.Zero)
            {
                await player.MagicEffectList.AddEffectAsync(new MagicEffect(remaining, HeroAura)).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Advances the calendar and starts the next compatible pair.</summary>
    internal async ValueTask TickAsync()
    {
        await this.EnsureWeekAsync().ConfigureAwait(false);
        try
        {
            if (this._term!.Manual.Any(a => a.Expires <= clock.GetUtcNow()))
            {
                await this.RefreshManualAsync().ConfigureAwait(false);
            }

            await this.RefreshDisplaysAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // A failed appearance lookup must not pause matchmaking.
            game.LoggerFactory.CreateLogger<OlympiadLeague>().LogWarning(ex, "Unable to refresh the Olympiad displays.");
        }

        try
        {
            await this.AnnounceRegistrationAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // A failed announcement must not pause matchmaking, either.
            game.LoggerFactory.CreateLogger<OlympiadLeague>().LogWarning(ex, "Unable to announce the Olympiad.");
        }

        Ticket? first = null;
        Ticket? second = null;
        Ticket[] dropped;
        Ticket[] held;
        string dropMessage;
        OlympiadSeason season;
        DateOnly day;
        using (await this._gate.LockAsync().ConfigureAwait(false))
        {
            if (this._queue.Count == 0 || this._term is not { } term)
            {
                return;
            }

            var local = this.LocalNow;
            season = term.Season;
            day = DateOnly.FromDateTime(local);
            var isOpen = this.Rules.IsOpen(local);
            dropMessage = isOpen ? nameof(PlayerMessage.OlyDropped) : nameof(PlayerMessage.OlyClosed);
            dropped = this._queue.Where(t => t.Day != day || !isOpen || this.CreateEntrant(t.Player) != t.Entry).ToArray();
            this._queue.RemoveAll(dropped.Contains);

            // Only registrations which waited the minimum time take part, in random order,
            // so typing the command at the same moment doesn't arrange an opponent.
            var now = clock.GetUtcNow();
            var waiting = this._queue.Where(t => now - t.Since >= this.Rules.QueueDelay && t.Player is { CurrentMap: not null, IsAlive: true }).ToArray();
            var ready = waiting.Where(t => IsAvailable(t.Player) && !DuelActions.IsInOtherFight(t.Player)).ToArray();

            // While all arenas are taken, everybody keeps its registration and waits for the next free one.
            if (now >= this._nextDraw && game.DuelRoomManager.HasFreeRoom)
            {
                Random.Shared.Shuffle(ready);
                foreach (var ticket in ready)
                {
                    second = ready.FirstOrDefault(other => season.CanPair(ticket.Entry, other.Entry, day, this.Rules));
                    if (second is not null)
                    {
                        first = ticket;
                        break;
                    }
                }
            }

            // Players who could fight, but e.g. forgot an open NPC window, are told so once.
            Array.ForEach(ready, t => t.IsToldToGetReady = false);
            held = waiting.Except(ready)
                .Where(t => !t.IsToldToGetReady && waiting.Any(other => season.CanPair(t.Entry, other.Entry, day, this.Rules)))
                .ToArray();
            Array.ForEach(held, t => t.IsToldToGetReady = true);

            if (first is not null && second is not null)
            {
                this._queue.Remove(first);
                this._queue.Remove(second);
            }
        }

        foreach (var ticket in dropped)
        {
            // Another character of the account may be in the game by now.
            this.Logger.LogInformation("Olympiad: {Player} was removed from the queue ({Reason}).", ticket.Entry.Name, dropMessage);
            if (ticket.Player.SelectedCharacter?.Id == ticket.Entry.Id && !ticket.Player.PlayerState.CurrentState.IsDisconnectedOrFinished())
            {
                await ticket.Player.ShowLocalizedBlueMessageAsync(dropMessage, this.Rules.Opens, this.Rules.Closes).ConfigureAwait(false);
            }
        }

        foreach (var ticket in held)
        {
            this.Logger.LogInformation("Olympiad: {Player} can't be drawn in the state {State}.", ticket.Entry.Name, ticket.Player.PlayerState.CurrentState);
            await ticket.Player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyHeld)).ConfigureAwait(false);
        }

        if (first is null || second is null)
        {
            return;
        }

        this.Logger.LogInformation(
            "Olympiad: {First} on {FirstMap} was drawn against {Second} on {SecondMap}.",
            first.Entry.Name,
            first.Player.CurrentMap?.Definition.Name,
            second.Entry.Name,
            second.Player.CurrentMap?.Definition.Name);
        bool started;
        try
        {
            await CloseRequestsAsync(first.Player).ConfigureAwait(false);
            await CloseRequestsAsync(second.Player).ConfigureAwait(false);
            started = await new DuelActions().StartMatchedDuelAsync(first.Player, second.Player, this.Rules.Duration, ReportAsync).ConfigureAwait(false);
        }
        catch
        {
            // The entrance fee may be paid already, so it isn't tried again without the players.
            await first.Player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyFailed)).ConfigureAwait(false);
            await second.Player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyFailed)).ConfigureAwait(false);
            throw;
        }

        if (!started)
        {
            // Something changed since the draw, e.g. another duel took the last arena. Nobody loses the registration or
            // the waiting time by that; who doesn't meet the requirements any more is removed with the next draw.
            this.Logger.LogInformation("Olympiad: the match of {First} and {Second} couldn't start, both keep waiting.", first.Entry.Name, second.Entry.Name);
            using var guard = await this._gate.LockAsync().ConfigureAwait(false);
            this._nextDraw = clock.GetUtcNow() + RetryDelay;
            this._queue.AddRange(new[] { first, second }.Where(ticket => !this._queue.Exists(t => t.Player == ticket.Player)));
        }

        async ValueTask ReportAsync(Player? winner)
        {
            Guid? winnerId = winner is null ? null : winner == first.Player ? first.Entry.Id : second.Entry.Id;
            using (await this._gate.LockAsync().ConfigureAwait(false))
            {
                await season.RecordAsync(new Match(day, first.Entry, second.Entry, winnerId)).ConfigureAwait(false);
                if (season == this._term?.Season && season.Monday == StartOfWeek(this.LocalNow))
                {
                    await this.PublishRankingAsync(season).ConfigureAwait(false);
                }
            }

            foreach (var ticket in new[] { first, second })
            {
                if (ticket.Player.SelectedCharacter?.Id == ticket.Entry.Id)
                {
                    var delta = winner is null ? 0 : winner == ticket.Player ? this.Rules.PointsPerWin : -this.Rules.PointsPerWin;
                    if (ticket.Player.Attributes is { } attributes && ticket.Player.DuelRoom?.State == DuelState.DuelFinished)
                    {
                        using (await this._shop.LockAsync().ConfigureAwait(false))
                        {
                            attributes[OlympiadPlugIn.Coins] += winner == ticket.Player ? this.Rules.WinCoins : this.Rules.ParticipationCoins;
                        }

                        await ticket.Player.SaveProgressAsync().ConfigureAwait(false);
                    }

                    await ticket.Player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyResult), delta).ConfigureAwait(false);
                }
            }
        }
    }

    /// <summary>Processes a player command in this league.</summary>
    /// <param name="player">The player.</param>
    /// <param name="argument">Command arguments.</param>
    internal async ValueTask HandleAsync(Player player, string argument)
    {
        await this.EnsureWeekAsync().ConfigureAwait(false);
        if (this._term is not { } term)
        {
            return;
        }

        var action = argument.ToLowerInvariant();
        if (!this.IsHost && action != "heroes" && !action.StartsWith("chat ", StringComparison.Ordinal))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyHost), this.Rules.HostServerId).ConfigureAwait(false);
            return;
        }

        if (action == "shop" || action.StartsWith("buy ", StringComparison.Ordinal))
        {
            await this.ShopAsync(player, action).ConfigureAwait(false);
            return;
        }

        if (action is "heroes" or "rank")
        {
            var rows = action == "heroes" ? term.Heroes : term.Season.Heroes(this.Rules);
            if (rows.Length == 0)
            {
                await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyEmpty)).ConfigureAwait(false);
            }

            foreach (var row in rows)
            {
                var className = game.Configuration.CharacterClasses.FirstOrDefault(c => c.Number == row.Player.ClassNumber)?.Name.GetTranslation(player.Culture);
                await player.ShowLocalizedBlueMessageAsync(action == "heroes" ? nameof(PlayerMessage.OlyHero) : nameof(PlayerMessage.OlyLeader), className, row.Player.Name, row.Points).ConfigureAwait(false);
            }

            return;
        }

        if (action.StartsWith("chat ", StringComparison.Ordinal) && this.IsHero(player))
        {
            if (player.Account?.ChatBanUntil > DateTime.UtcNow)
            {
                return;
            }

            var cancel = new CancelEventArgs();
            game.PlugInManager.GetPlugInPoint<IChatMessageReceivedPlugIn>()?.ChatMessageReceived(player, argument[5..], cancel);
            if (!cancel.Cancel)
            {
                // The system messages fade out soon, so the chat window shows the message as well.
                await game.ShowGlobalLocalizedMessageAsync(MessageType.BlueNormal, nameof(PlayerMessage.OlyChat), player.Name, argument[5..]).ConfigureAwait(false);
                await game.ForEachPlayerAsync(receiver => receiver.ShowTaggedChatMessageAsync(player.Name, nameof(PlayerMessage.OlyChatWindow), argument[5..]).AsTask()).ConfigureAwait(false);
                await player.NotifyChatMessageSentAsync(argument[5..], ChatMessageType.World).ConfigureAwait(false);
            }

            return;
        }

        if (action is "open" or "leave")
        {
            string message;
            using (await this._gate.LockAsync().ConfigureAwait(false))
            {
                var local = this.LocalNow;
                var day = DateOnly.FromDateTime(local);
                var previous = this._queue.Find(t => t.Player == player);
                this._queue.RemoveAll(t => t.Player == player);
                if (action == "leave")
                {
                    message = nameof(PlayerMessage.OlyLeft);
                }
                else if (!this.Rules.IsOpen(local))
                {
                    message = nameof(PlayerMessage.OlyClosed);
                }
                else if (this.Rewards.WearsWeapon(player))
                {
                    message = nameof(PlayerMessage.OlyHeroWeapon);
                }
                else if (previous is not null && previous.Day == day && previous.Entry == this.CreateEntrant(player))
                {
                    // Typing the command again must not start the waiting time anew.
                    this._queue.Add(previous);
                    message = nameof(PlayerMessage.OlyStillQueued);
                }
                else if (player.SelectedCharacter is { } character && term.Season.Played(character.Id, day) >= this.Rules.DailyLimit)
                {
                    message = nameof(PlayerMessage.OlyDailyLimit);
                }
                else if ((this.FindObstacle(player) ?? FindBlockingState(player)) is { } obstacle)
                {
                    message = obstacle;
                }
                else if (this.CreateEntrant(player) is { } entrant)
                {
                    this._queue.Add(new Ticket(player, entrant, day, clock.GetUtcNow()));
                    message = nameof(PlayerMessage.OlyQueued);
                }
                else
                {
                    message = nameof(PlayerMessage.OlyUnavailable);
                }

                this.Logger.LogInformation("Olympiad: /oly {Action} of {Player} on {Map}: {Result}, {Count} waiting.", action, player.Name, player.CurrentMap?.Definition.Name, message, this._queue.Count);
            }

            var duel = player.GameContext.Configuration.DuelConfiguration;
            await player.ShowLocalizedBlueMessageAsync(
                message,
                this.Rules.Opens,
                this.Rules.Closes,
                (int)Math.Ceiling(this.Rules.QueueDelay.TotalMinutes),
                duel?.MinimumCharacterLevel,
                duel?.EntranceFee,
                this.Rules.DailyLimit).ConfigureAwait(false);
            return;
        }

        var own = term.Season.Ranking(this.Rules).FirstOrDefault(s => s.Player.Id == player.SelectedCharacter?.Id);
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyHelp)).ConfigureAwait(false);
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyScore), own?.Points ?? this.Rules.InitialPoints, own?.Wins ?? 0, own?.Losses ?? 0).ConfigureAwait(false);
    }

    /// <summary>Previews the same eligible class leaders used at the automatic handover.</summary>
    internal async ValueTask<(DateOnly Monday, OlympiadHero[] Current, OlympiadHero[] Leaders)> PreviewAsync()
    {
        await this.EnsureWeekAsync().ConfigureAwait(false);
        using var guard = await this._gate.LockAsync().ConfigureAwait(false);
        var term = this._term!;
        return (term.Season.Monday, Project(term.Official), Project(term.Season.Heroes(this.Rules)));
    }

    /// <summary>Gets the characters waiting for an opponent, the longest waiting first.</summary>
    internal async ValueTask<OlympiadQueueEntry[]> GetQueueAsync()
    {
        using var guard = await this._gate.LockAsync().ConfigureAwait(false);
        var now = clock.GetUtcNow();
        return this._queue.OrderBy(t => t.Since).Select(t => new OlympiadQueueEntry(t.Entry.Name, t.Player.SelectedCharacter?.CharacterClass?.Number ?? t.Entry.ClassNumber, now - t.Since)).ToArray();
    }

    /// <summary>Commits a confirmed snapshot without closing the season or clearing the queue.</summary>
    /// <param name="monday">The previewed week.</param>
    /// <param name="current">The titles that would be replaced.</param>
    /// <param name="leaders">The approved class leaders.</param>
    internal async ValueTask<bool> DeclareAsync(DateOnly monday, OlympiadHero[] current, OlympiadHero[] leaders)
    {
        Standing[] heroes;
        Standing[] retiring;
        using (await this._gate.LockAsync().ConfigureAwait(false))
        {
            if (!this.IsHost || this._term is not { } term || term.Season.Monday != monday || StartOfWeek(this.LocalNow) != monday
                || leaders.Length == 0 || !Project(term.Official).SequenceEqual(current))
            {
                return false;
            }

            heroes = term.Season.Heroes(this.Rules);
            if (!Project(heroes).SequenceEqual(leaders))
            {
                return false;
            }

            var path = this.DeclarationPath(monday);
            await File.WriteAllTextAsync(path + ".tmp", JsonSerializer.Serialize(heroes)).ConfigureAwait(false);
            File.Move(path + ".tmp", path, true);
            retiring = term.Official;
            this._term = new Term(term.Season, heroes, term.Manual);
            await this.PublishHeroesAsync(monday, this._term.Heroes).ConfigureAwait(false);
        }

        await this.AnnounceAsync(retiring, heroes).ConfigureAwait(false);
        return true;
    }

    /// <summary>Refreshes another channel from the host's committed declaration.</summary>
    /// <param name="monday">The declared week.</param>
    internal async ValueTask RefreshHeroesAsync(DateOnly monday)
    {
        Standing[] heroes;
        Standing[] retiring;
        using (await this._gate.LockAsync().ConfigureAwait(false))
        {
            if (this.IsHost || this._term is not { } term || term.Season.Monday != monday || StartOfWeek(this.LocalNow) != monday)
            {
                return;
            }

            heroes = await this.ReadDeclarationAsync(monday).ConfigureAwait(false) ?? throw new InvalidDataException();
            retiring = term.Official;
            this._term = new Term(term.Season, heroes, term.Manual);
        }

        await this.AnnounceAsync(retiring, heroes).ConfigureAwait(false);
    }

    /// <summary>Reads the titles which would be affected by an appointment.</summary>
    /// <param name="family">The final class number.</param>
    internal async ValueTask<OlympiadTitlePreview> PreviewTitleAsync(byte family)
    {
        await this.EnsureWeekAsync().ConfigureAwait(false);
        using var guard = await this._gate.LockAsync().ConfigureAwait(false);
        return this.Snapshot(this._term!, family);
    }

    /// <summary>Commits a manual title independently of matches and earned titles.</summary>
    /// <param name="candidate">The selected character.</param>
    /// <param name="preview">The confirmed class state.</param>
    /// <param name="mode">test, real or remove.</param>
    /// <param name="hours">One hour, 24 hours or zero for the remaining week.</param>
    internal async ValueTask<bool> SetTitleAsync(Entrant candidate, OlympiadTitlePreview preview, string mode, int hours)
    {
        Standing[] retiring;
        using (await this._gate.LockAsync().ConfigureAwait(false))
        {
            var now = clock.GetUtcNow();
            if (!this.IsHost || this._term is not { } term || StartOfWeek(this.LocalNow) != preview.Monday
                || this.Snapshot(term, candidate.ClassNumber) != preview || hours is not (0 or 1 or 24)
                || mode is not ("test" or "real" or "remove")
                || (mode == "remove" ? preview.Manual?.CharacterId != candidate.Id : preview.Official?.CharacterId == candidate.Id))
            {
                return false;
            }

            var manual = term.Manual.Where(a => a.Holder.Player.ClassNumber != candidate.ClassNumber && a.Expires > now).ToList();
            if (mode != "remove")
            {
                var end = new DateTimeOffset(preview.Monday.AddDays(7).ToDateTime(TimeOnly.MinValue), this.Rules.UtcOffset);
                var expires = hours == 0 || now.AddHours(hours) > end ? end : now.AddHours(hours);
                var rank = term.Season.Ranking(this.Rules).FirstOrDefault(h => h.Player.Id == candidate.Id);
                var holder = new Standing(candidate, rank?.Points ?? 0, rank?.Wins ?? 0, rank?.Losses ?? 0);
                manual.Add(new Appointment(holder, mode == "test", expires, Guid.NewGuid()));
            }

            var path = this.ManualPath(preview.Monday);
            await File.WriteAllTextAsync(path + ".tmp", JsonSerializer.Serialize(manual)).ConfigureAwait(false);
            File.Move(path + ".tmp", path, true);
            retiring = term.All;
            this._term = new Term(term.Season, term.Official, manual.ToArray());
        }

        await this.SyncManualAsync(retiring).ConfigureAwait(false);
        return true;
    }

    /// <summary>Reloads appointments on other channels and retires expired titles.</summary>
    internal async ValueTask RefreshManualAsync()
    {
        await this.EnsureWeekAsync().ConfigureAwait(false);
        Standing[] retiring;
        using (await this._gate.LockAsync().ConfigureAwait(false))
        {
            var term = this._term!;
            var active = this.IsHost
                ? term.Manual.Where(a => a.Expires > clock.GetUtcNow()).ToArray()
                : await this.ReadManualAsync(term.Season.Monday).ConfigureAwait(false);
            retiring = term.All;
            this._term = new Term(term.Season, term.Official, active);
        }

        await this.SyncManualAsync(retiring).ConfigureAwait(false);
    }

    /// <summary>Declines the unanswered requests of a drawn player and forgets an NPC which it left without closing the window.</summary>
    /// <param name="player">The player.</param>
    internal static async ValueTask CloseRequestsAsync(Player player)
    {
        if (player.DuelRoom is { } duelRoom)
        {
            await duelRoom.CancelRequestAsync().ConfigureAwait(false);
        }

        if (player.PlayerState.CurrentState == PlayerState.PartyRequest)
        {
            await new PartyResponseAction().HandleResponseAsync(player, false).ConfigureAwait(false);
        }
        else if (player.PlayerState.CurrentState == PlayerState.TradeRequested)
        {
            // Declining clears the temporary storage of both, which may still hold items of a crafting window.
            await player.ReturnTemporaryStorageItemsAsync().ConfigureAwait(false);
            if (player.TradingPartner is Player partner)
            {
                await partner.ReturnTemporaryStorageItemsAsync().ConfigureAwait(false);
            }

            await new TradeAcceptAction().HandleTradeAcceptAsync(player, false).ConfigureAwait(false);
        }

        if (player.PlayerState.CurrentState == PlayerState.EnteredWorld)
        {
            player.OpenedNpc = null;
        }
    }

    private static OlympiadHero[] Project(Standing[] rows)
        => rows.Select(s => new OlympiadHero(s.Player.Id, s.Player.Name, s.Player.ClassNumber, s.Points, s.Wins, s.Losses)).ToArray();

    /// <summary>
    /// Determines whether the player can be warped to the arena right now. A queued player who died,
    /// changes the map or talks to an NPC keeps its registration and is drawn once it's available again.
    /// A request of another player doesn't count, because it may stay unanswered while the player is farming unattended.
    /// </summary>
    private static bool IsAvailable(Player player)
        => player.CurrentMap is not null && player.IsAlive
            && (player.PlayerState.CurrentState == PlayerState.EnteredWorld
                || player.PlayerState.CurrentState == PlayerState.PartyRequest
                || player.PlayerState.CurrentState == PlayerState.TradeRequested);

    /// <summary>Finds the message about the momentary state which makes the player unavailable, see <see cref="IsAvailable"/>.</summary>
    private static string? FindBlockingState(Player player)
    {
        if (IsAvailable(player))
        {
            return null;
        }

        var state = player.PlayerState.CurrentState;
        return state == PlayerState.NpcDialogOpened || state == PlayerState.TradeOpened || state == PlayerState.TradeButtonPressed
            ? nameof(PlayerMessage.OlyWindowOpen)
            : nameof(PlayerMessage.OlyNotInGame);
    }

    private bool HasTitle(Term term, Guid id, bool includeTests)
        => term.Official.Any(h => h.Player.Id == id)
            || term.Manual.Any(a => a.Holder.Player.Id == id && (includeTests || !a.Test) && a.Expires > clock.GetUtcNow());

    private async ValueTask SyncManualAsync(Standing[] retiring)
    {
        await this.AnnounceAsync(retiring, []).ConfigureAwait(false);
        if (this.IsHost)
        {
            using var guard = await this._gate.LockAsync().ConfigureAwait(false);
            var term = this._term!;
            await this.PublishHeroesAsync(term.Season.Monday, term.Heroes).ConfigureAwait(false);
        }
    }

    private OlympiadTitlePreview Snapshot(Term term, byte family)
    {
        var manual = term.Manual.FirstOrDefault(a => a.Holder.Player.ClassNumber == family && a.Expires > clock.GetUtcNow());
        return new OlympiadTitlePreview(
            term.Season.Monday,
            family,
            Project(term.Official).FirstOrDefault(h => h.ClassNumber == family),
            manual is null ? null : Project([manual.Holder]).Single(),
            manual?.Test,
            manual?.Expires,
            manual?.Revision);
    }

    private string ManualPath(DateOnly monday)
        => Path.Combine(this.Rules.DirectoryPath, $"manual-{this.Rules.HostServerId}-{monday:yyyy-MM-dd}.json");

    private async ValueTask<Appointment[]> ReadManualAsync(DateOnly monday)
    {
        var path = this.ManualPath(monday);
        if (!File.Exists(path))
        {
            return [];
        }

        var rows = JsonSerializer.Deserialize<Appointment[]>(await File.ReadAllTextAsync(path).ConfigureAwait(false)) ?? throw new InvalidDataException(path);
        return rows.Where(a => a.Expires > clock.GetUtcNow()).ToArray();
    }

    /// <summary>Finds the message about the first requirement which the player doesn't meet.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The key of the message; or <c>null</c>, if the player meets all of them.</returns>
    private string? FindObstacle(Player player)
    {
        if (player.SelectedCharacter is not { CharacterClass: not null } character || player.Account is not { } account
            || player.PlayerState.CurrentState.IsDisconnectedOrFinished()
            || player.GameContext.Configuration.DuelConfiguration is not { } duel
            || player.GameContext.OfflinePlayerManager.IsActive(account.LoginName))
        {
            return nameof(PlayerMessage.OlyUnavailable);
        }

        return player switch
        {
            _ when this.Rewards.WearsWeapon(player) => nameof(PlayerMessage.OlyHeroWeapon),
            _ when player.Level < duel.MinimumCharacterLevel => nameof(PlayerMessage.OlyLowLevel),
            _ when player.Money < duel.EntranceFee => nameof(PlayerMessage.OlyLowZen),
            _ when character.State >= HeroState.PlayerKiller2ndStage => nameof(PlayerMessage.OlyMurderer),
            { CurrentMiniGame: not null } => nameof(PlayerMessage.OlyInEvent),
            { DuelRoom.State: not DuelState.DuelRequested } or { OlympiadReturn: not null } => nameof(PlayerMessage.OlyInDuel),
            _ => null,
        };
    }

    private Entrant? CreateEntrant(Player player)
    {
        if (this.FindObstacle(player) is not null
            || player.SelectedCharacter is not { CharacterClass: { } characterClass } character || player.Account is not { } account)
        {
            return null;
        }

        // Class promotions compete for the same title.
        return new Entrant(character.Id, account.GetId(), player.Name, OlympiadSeason.GetFamily(characterClass).Number);
    }

    private async ValueTask RefreshDisplaysAsync()
    {
        using var guard = await this._displayGate.LockAsync().ConfigureAwait(false);
        if (this._term is not { } term)
        {
            return;
        }

        var now = this.LocalNow;
        var stages = new List<GameMap>();
        foreach (var mapId in OlympiadStatue.Centers.Keys)
        {
            if (await game.GetMapAsync(mapId, false).ConfigureAwait(false) is { IsTornDown: false } stage)
            {
                stages.Add(stage);
            }
        }

        if (stages.Count == 0 && (!this.IsHost || term.Heroes.Length == 0))
        {
            return;
        }

        var changed = term.Heroes != this._displayedHeroes || !this._statueMaps.SetEquals(stages.Select(stage => stage.Id));
        if (!changed && now < this._nextDisplayCheck)
        {
            return;
        }

        this._nextDisplayCheck = now.AddSeconds(10);
        this._statueMaps.Clear();
        this._statueMaps.UnionWith(stages.Select(stage => stage.Id));
        this._displayedHeroes = term.Heroes;
        var reload = changed || now >= this._nextSavedCheck;
        if (!reload && stages.Count == 0)
        {
            return;
        }

        var previous = stages.SelectMany(stage => stage.GetNpcsInRange(OlympiadStatue.Centers[stage.MapId], 16)).OfType<OlympiadStatue>().ToArray();
        var outfits = new Dictionary<byte, OlympiadOutfit>();
        foreach (var hero in term.Heroes)
        {
            var entrant = hero.Player;
            if (game.GetPlayerByCharacterName(entrant.Name) is { SelectedCharacter: { } live } player && live.Id == entrant.Id)
            {
                outfits[entrant.ClassNumber] = new OlympiadOutfit(live, player.AppearanceData);
            }
            else if (!reload && previous.FirstOrDefault(p => p.Outfit.CharacterId == entrant.Id) is { } cached)
            {
                outfits[entrant.ClassNumber] = cached.Outfit;
            }
            else
            {
                using var context = game.PersistenceContextProvider.CreateNewPlayerContext(game.Configuration);
                var account = await context.GetByIdAsync<Account>(entrant.Account).ConfigureAwait(false);
                if (account?.Characters.FirstOrDefault(c => c.Id == entrant.Id) is { CharacterClass: not null } saved)
                {
                    outfits[entrant.ClassNumber] = new OlympiadOutfit(saved);
                }
            }
        }

        foreach (var stage in stages)
        {
            await OlympiadStatue.PlaceAsync(stage, game.Configuration, outfits).ConfigureAwait(false);
        }

        if (reload)
        {
            if (this.IsHost && term.Heroes.Length > 0)
            {
                var guilds = new Dictionary<byte, string>();
                try
                {
                    using var context = game.PersistenceContextProvider.CreateNewGuildContext();
                    foreach (var (family, outfit) in outfits)
                    {
                        if (await context.GetGuildMembershipAsync(outfit.Name).ConfigureAwait(false) is { } member
                            && member.CharacterId == outfit.CharacterId
                            && await context.GetByIdAsync<DataModel.Entities.Guild>(member.GuildId).ConfigureAwait(false) is { Name: { } name })
                        {
                            guilds[family] = name;
                        }
                    }
                }
                catch (Exception ex)
                {
                    game.LoggerFactory.CreateLogger<OlympiadLeague>().LogWarning(ex, "Unable to refresh public hero guild names.");
                }

                // A declaration may have replaced the title holders while the outfits loaded.
                using var publication = await this._gate.LockAsync().ConfigureAwait(false);
                if (this._term == term)
                {
                    await this.PublishBoardAsync("heroes", term.Season.Monday, term.Heroes, outfits, guilds).ConfigureAwait(false);
                }
            }

            this._nextSavedCheck = now.AddMinutes(2);
        }
    }

    private async ValueTask ShopAsync(Player player, string action)
    {
        if (player.Attributes is not { } attributes || player.DuelRoom is not null || player.PlayerState.CurrentState != PlayerState.EnteredWorld)
        {
            return;
        }

        if (action != "shop" && this.Rules.Offers.FirstOrDefault(o => o.Key == action[4..] && o.Points > 0) is { } offer
            && RewardItems.FindDefinition(player, offer.ItemGroup, offer.ItemNumber) is { } item)
        {
            using (await this._shop.LockAsync().ConfigureAwait(false))
            {
                if (attributes[OlympiadPlugIn.Coins] < offer.Points)
                {
                    await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyCoins), (int)attributes[OlympiadPlugIn.Coins]).ConfigureAwait(false);
                    return;
                }

                if (await RewardItems.TryGiveAsync(player, item, offer.ItemLevel, () => attributes[OlympiadPlugIn.Coins] -= offer.Points).ConfigureAwait(false) is null)
                {
                    await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.MedalsInventoryFull)).ConfigureAwait(false);
                    return;
                }
            }

            await player.SaveProgressAsync().ConfigureAwait(false);
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyCoins), (int)attributes[OlympiadPlugIn.Coins]).ConfigureAwait(false);
            return;
        }

        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyCoins), (int)attributes[OlympiadPlugIn.Coins]).ConfigureAwait(false);
        foreach (var entry in this.Rules.Offers.Where(o => o.Points > 0 && RewardItems.FindDefinition(player, o.ItemGroup, o.ItemNumber) is not null))
        {
            var name = RewardItems.GetName(player, entry.Name, entry.ItemGroup, entry.ItemNumber, entry.ItemLevel);
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyOffer), entry.Key, name, entry.Points).ConfigureAwait(false);
        }
    }

    private string DeclarationPath(DateOnly monday)
        => Path.Combine(this.Rules.DirectoryPath, $"declaration-{this.Rules.HostServerId}-{monday:yyyy-MM-dd}.json");

    private async ValueTask<Standing[]?> ReadDeclarationAsync(DateOnly monday)
    {
        var path = this.DeclarationPath(monday);
        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<Standing[]>(stream).ConfigureAwait(false) ?? throw new InvalidDataException(path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    private async ValueTask EnsureWeekAsync()
    {
        var monday = StartOfWeek(this.LocalNow);
        if (this._term?.Season.Monday == monday)
        {
            return;
        }

        Standing[] heroes;
        Standing[] retiring;
        using (await this._gate.LockAsync().ConfigureAwait(false))
        {
            if (this._term?.Season.Monday == monday)
            {
                return;
            }

            Directory.CreateDirectory(this.Rules.DirectoryPath);
            var current = new OlympiadSeason(this.Rules.DirectoryPath, this.Rules.HostServerId, monday);
            var previous = new OlympiadSeason(this.Rules.DirectoryPath, this.Rules.HostServerId, monday.AddDays(-7));
            if (this.IsHost)
            {
                await current.LoadAsync().ConfigureAwait(false);
            }

            await previous.LoadAsync().ConfigureAwait(false);
            retiring = this._term?.All ?? [];
            heroes = await this.ReadDeclarationAsync(monday).ConfigureAwait(false) ?? previous.Heroes(this.Rules);
            this._term = new Term(current, heroes, await this.ReadManualAsync(monday).ConfigureAwait(false));
            if (this.IsHost)
            {
                await this.PublishHeroesAsync(monday, this._term.Heroes).ConfigureAwait(false);
                await this.PublishRankingAsync(current).ConfigureAwait(false);
            }

            this._queue.Clear();
        }

        await this.AnnounceAsync(retiring, heroes).ConfigureAwait(false);
    }

    /// <summary>Tells everybody that the registration opens soon, opened or is still open.</summary>
    /// <remarks>
    /// The players of the other servers are told, too. The command tells them which server they have to join.
    /// Only the host notifies the plugins, so that external systems get each announcement once.
    /// </remarks>
    private async ValueTask AnnounceRegistrationAsync()
    {
        var rules = this.Rules;
        var local = this.LocalNow;

        // The ticks can overlap, so the announcement is claimed by the exchange.
        if (rules.GetAnnouncement(local) is not { } announcement
            || local - announcement.DueAt >= AnnouncementTolerance
            || Interlocked.Exchange(ref this._announcedTicks, announcement.DueAt.Ticks) == announcement.DueAt.Ticks)
        {
            return;
        }

        var (dueAt, opensAt) = announcement;
        if (dueAt < opensAt)
        {
            var minutes = (int)Math.Max(1, Math.Round((opensAt - local).TotalMinutes));
            await game.ShowGlobalLocalizedMessageAsync(MessageType.GoldenCenter, nameof(PlayerMessage.OlySoon), minutes).ConfigureAwait(false);
        }
        else if (dueAt == opensAt)
        {
            await game.ShowGlobalLocalizedMessageAsync(MessageType.GoldenCenter, nameof(PlayerMessage.OlyOpened)).ConfigureAwait(false);
        }
        else
        {
            await game.ShowGlobalLocalizedMessageAsync(MessageType.GoldenCenter, nameof(PlayerMessage.OlyRunning), rules.Closes).ConfigureAwait(false);
        }

        if (this.IsHost)
        {
            var opensAtUtc = DateTime.SpecifyKind(opensAt - rules.UtcOffset, DateTimeKind.Utc);
            var closesAtUtc = opensAtUtc + (rules.Closes - rules.Opens);
            await game.PlugInManager.NotifyPlugInsAsync<IOlympiadAnnouncedPlugIn>(
                p => p.OlympiadAnnouncedAsync(game, opensAtUtc, closesAtUtc, dueAt > opensAt),
                game.LoggerFactory.CreateLogger<OlympiadLeague>()).ConfigureAwait(false);
        }
    }

    private async ValueTask AnnounceAsync(Standing[] retiring, Standing[] heroes)
    {
        var players = await game.GetPlayersAsync().ConfigureAwait(false);
        foreach (var player in players)
        {
            if (player.SelectedCharacter is not { } character)
            {
                continue;
            }

            if (retiring.Any(s => s.Player.Id == character.Id) || this.IsHero(player))
            {
                await this.SettleAsync(player).ConfigureAwait(false);
                await player.ForEachWorldObserverAsync<IUpdateCharacterHeroStatePlugIn>(p => p.UpdateCharacterHeroStateAsync(player), true).ConfigureAwait(false);
            }

            foreach (var hero in heroes)
            {
                var name = game.Configuration.CharacterClasses.FirstOrDefault(c => c.Number == hero.Player.ClassNumber)?.Name.GetTranslation(player.Culture);
                await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyHero), name, hero.Player.Name, hero.Points).ConfigureAwait(false);
            }
        }
    }

    private ValueTask PublishHeroesAsync(DateOnly monday, Standing[] heroes)
        => this.PublishBoardAsync("heroes", monday, heroes);

    private async ValueTask PublishRankingAsync(OlympiadSeason season)
    {
        try
        {
            await this.PublishBoardAsync("olympiad", season.Monday, season.Ranking(this.Rules)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Website availability must not affect match rewards.
            game.LoggerFactory.CreateLogger<OlympiadLeague>().LogWarning(ex, "Unable to publish the weekly Olympiad ranking.");
        }
    }

    private async ValueTask PublishBoardAsync(string board, DateOnly monday, Standing[] standings, Dictionary<byte, OlympiadOutfit>? outfits = null, Dictionary<byte, string>? guilds = null)
    {
        // Only this projection is intended for the website. Keep account and character ids private.
        var directory = Directory.CreateDirectory(Path.Combine(this.Rules.DirectoryPath, "public"));
        var path = Path.Combine(directory.FullName, $"{board}-{this.Rules.HostServerId}.json");
        var rows = standings.Select((hero, index) => new
        {
            rank = index + 1,
            name = hero.Player.Name,
            guild = guilds?.GetValueOrDefault(hero.Player.ClassNumber),
            equipment = outfits?.GetValueOrDefault(hero.Player.ClassNumber)?.EquippedItems
                .Where(item => item.ItemSlot <= InventoryConstants.WingsSlot && item.Definition is not null)
                .Select(item => new { slot = item.ItemSlot, group = item.Definition!.Group, number = item.Definition.Number, level = item.Level }),
            characterClass = game.Configuration.CharacterClasses.FirstOrDefault(c => c.Number == hero.Player.ClassNumber)?.Name.GetTranslation(System.Globalization.CultureInfo.InvariantCulture),
            totalScore = hero.Points,
            wins = hero.Wins,
            losses = hero.Losses,
        });
        var expires = new DateTimeOffset(monday.AddDays(7).ToDateTime(TimeOnly.MinValue), this.Rules.UtcOffset);
        await File.WriteAllTextAsync(path + ".tmp", JsonSerializer.Serialize(new { expires, rows })).ConfigureAwait(false);
        File.Move(path + ".tmp", path, true);
    }

    private sealed record Ticket(Player Player, Entrant Entry, DateOnly Day, DateTimeOffset Since)
    {
        /// <summary>Gets or sets a value indicating whether the player was told what keeps it from being drawn.</summary>
        internal bool IsToldToGetReady { get; set; }
    }

    // Season 6 renders three orbiting lights for this otherwise unused visual slot.
    private sealed class HeroAuraDefinition : MagicEffectDefinition
    {
        internal HeroAuraDefinition()
        {
            this.Number = OlympiadPlugIn.HeroAuraNumber;
            this.Name = "Olympiad Hero";
            this.InformObservers = true;
            this.StopByDeath = false;
            this.PowerUpDefinitions = [];
        }
    }

    private sealed record Appointment(Standing Holder, bool Test, DateTimeOffset Expires, Guid Revision);

    private sealed record Term(OlympiadSeason Season, Standing[] Official, Appointment[] Manual)
    {
        // Keep earned benefits while the class display is temporarily occupied.
        internal Standing[] All { get; } = [.. Manual.Select(a => a.Holder), .. Official];

        internal Standing[] Heroes { get; } = Manual.Select(a => a.Holder).Concat(Official).DistinctBy(h => h.Player.ClassNumber).OrderBy(h => h.Player.ClassNumber).ToArray();
    }
}
