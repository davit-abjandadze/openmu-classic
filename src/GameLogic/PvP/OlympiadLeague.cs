// <copyright file="OlympiadLeague.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using System.ComponentModel;
using System.IO;
using System.Text.Json;
using MUnique.OpenMU.GameLogic.PlayerActions.Chat;
using MUnique.OpenMU.GameLogic.PlayerActions.Duel;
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
    private static readonly HeroAuraDefinition HeroAura = new();
    private readonly AsyncLock _gate = new();
    private readonly AsyncLock _shop = new();
    private readonly List<Ticket> _queue = [];
    private readonly AsyncLock _displayGate = new();
    private DateTime _nextDisplayCheck;
    private DateTime _nextSavedCheck;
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

    private bool IsHost => game is not IGameServerContext server || server.Id == this.Rules.HostServerId;

    /// <summary>Checks the character identity and the current title period.</summary>
    /// <param name="player">The player.</param>
    internal bool IsHero(Player player)
        => this._term is { } term && term.Season.Monday == StartOfWeek(this.LocalNow)
            && player.SelectedCharacter is { } character && term.Heroes.Any(s => s.Player.Id == character.Id);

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
        await this.UpdateAuraAsync(player).ConfigureAwait(false);
        try
        {
            await this.EnsureWeekAsync().ConfigureAwait(false);
            if (this._term is { } term && term.Season.Monday == StartOfWeek(this.LocalNow))
            {
                await this.Rewards.SettleAsync(player, term.Season.Monday, this.IsHero(player), this.Rules).ConfigureAwait(false);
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
            await this.RefreshDisplaysAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // A failed appearance lookup must not pause matchmaking.
            game.LoggerFactory.CreateLogger<OlympiadLeague>().LogWarning(ex, "Unable to refresh the Olympiad displays.");
        }

        Ticket? first = null;
        Ticket? second = null;
        Ticket[] dropped;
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
            var ready = this._queue.Where(t => now - t.Since >= this.Rules.QueueDelay && IsAvailable(t.Player)).ToArray();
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

            if (first is not null && second is not null)
            {
                this._queue.Remove(first);
                this._queue.Remove(second);
            }
        }

        foreach (var ticket in dropped)
        {
            // Another character of the account may be in the game by now.
            if (ticket.Player.SelectedCharacter?.Id == ticket.Entry.Id && !ticket.Player.PlayerState.CurrentState.IsDisconnectedOrFinished())
            {
                await ticket.Player.ShowLocalizedBlueMessageAsync(dropMessage, this.Rules.Opens, this.Rules.Closes).ConfigureAwait(false);
            }
        }

        if (first is null || second is null)
        {
            return;
        }

        if (!await new DuelActions().StartMatchedDuelAsync(first.Player, second.Player, this.Rules.Duration, ReportAsync).ConfigureAwait(false))
        {
            await first.Player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyFailed)).ConfigureAwait(false);
            await second.Player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyFailed)).ConfigureAwait(false);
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
                await game.ShowGlobalLocalizedMessageAsync(MessageType.BlueNormal, nameof(PlayerMessage.OlyChat), player.Name, argument[5..]).ConfigureAwait(false);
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
                else if (!IsAvailable(player) || this.CreateEntrant(player) is not { } entrant || term.Season.Played(entrant.Id, day) >= this.Rules.DailyLimit)
                {
                    message = nameof(PlayerMessage.OlyUnavailable);
                }
                else
                {
                    this._queue.Add(new Ticket(player, entrant, day, clock.GetUtcNow()));
                    message = nameof(PlayerMessage.OlyQueued);
                }
            }

            await player.ShowLocalizedBlueMessageAsync(message, this.Rules.Opens, this.Rules.Closes, (int)Math.Ceiling(this.Rules.QueueDelay.TotalMinutes)).ConfigureAwait(false);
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
        return (term.Season.Monday, Project(term.Heroes), Project(term.Season.Heroes(this.Rules)));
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
                || leaders.Length == 0 || !Project(term.Heroes).SequenceEqual(current))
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
            retiring = term.Heroes;
            this._term = term with { Heroes = heroes };
            await this.PublishHeroesAsync(monday, heroes).ConfigureAwait(false);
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
            retiring = term.Heroes;
            this._term = term with { Heroes = heroes };
        }

        await this.AnnounceAsync(retiring, heroes).ConfigureAwait(false);
    }

    private static OlympiadHero[] Project(Standing[] rows)
        => rows.Select(s => new OlympiadHero(s.Player.Id, s.Player.Name, s.Player.ClassNumber, s.Points, s.Wins, s.Losses)).ToArray();

    /// <summary>
    /// Determines whether the player can be warped to the arena right now. A queued player who died,
    /// changes the map or talks to an NPC keeps its registration and is drawn once it's available again.
    /// </summary>
    private static bool IsAvailable(Player player)
        => player.CurrentMap is not null && player.IsAlive && player.PlayerState.CurrentState == PlayerState.EnteredWorld;

    private Entrant? CreateEntrant(Player player)
    {
        if (this.Rewards.WearsWeapon(player) || player.SelectedCharacter is not { CharacterClass: { } characterClass } character || player.Account is not { } account
            || player.PlayerState.CurrentState.IsDisconnectedOrFinished()
            || player.DuelRoom is not null || player.OlympiadReturn is not null || player.Party is not null || player.CurrentMiniGame is not null
            || player.GameContext.Configuration.DuelConfiguration is not { } duel || player.Level < duel.MinimumCharacterLevel
            || player.Money < duel.EntranceFee || player.GameContext.OfflinePlayerManager.IsActive(account.LoginName))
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

        if (stages.Count == 0)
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
            retiring = this._term?.Heroes ?? [];
            heroes = await this.ReadDeclarationAsync(monday).ConfigureAwait(false) ?? previous.Heroes(this.Rules);
            if (this.IsHost)
            {
                await this.PublishHeroesAsync(monday, heroes).ConfigureAwait(false);
                await this.PublishRankingAsync(current).ConfigureAwait(false);
            }

            this._term = new Term(current, heroes);
            this._queue.Clear();
        }

        await this.AnnounceAsync(retiring, heroes).ConfigureAwait(false);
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

    private async ValueTask PublishBoardAsync(string board, DateOnly monday, Standing[] standings)
    {
        // Only this projection is intended for the website. Keep account and character ids private.
        var directory = Directory.CreateDirectory(Path.Combine(this.Rules.DirectoryPath, "public"));
        var path = Path.Combine(directory.FullName, $"{board}-{this.Rules.HostServerId}.json");
        var rows = standings.Select((hero, index) => new
        {
            rank = index + 1,
            name = hero.Player.Name,
            characterClass = game.Configuration.CharacterClasses.FirstOrDefault(c => c.Number == hero.Player.ClassNumber)?.Name.GetTranslation(System.Globalization.CultureInfo.InvariantCulture),
            totalScore = hero.Points,
            wins = hero.Wins,
            losses = hero.Losses,
        });
        var expires = new DateTimeOffset(monday.AddDays(7).ToDateTime(TimeOnly.MinValue), this.Rules.UtcOffset);
        await File.WriteAllTextAsync(path + ".tmp", JsonSerializer.Serialize(new { expires, rows })).ConfigureAwait(false);
        File.Move(path + ".tmp", path, true);
    }

    private sealed record Ticket(Player Player, Entrant Entry, DateOnly Day, DateTimeOffset Since);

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

    private sealed record Term(OlympiadSeason Season, Standing[] Heroes);
}
