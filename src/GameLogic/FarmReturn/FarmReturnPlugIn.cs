// <copyright file="FarmReturnPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.FarmReturn;

using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.GameLogic.AccountLinking;
using MUnique.OpenMU.GameLogic.MuHelper;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.CharacterNotifications;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Remembers where the characters hunt, and brings them back there: when their player asks for it outside of the game,
/// e.g. by a button in Telegram, or by itself after a death. The command <c>/addspot</c> saves more places, see
/// <see cref="SaveFarmPlaceChatCommandPlugIn"/>, and <c>/spot</c> shows and deletes them.
/// </summary>
/// <remarks>
/// It's sold for donations, see <see cref="Status"/>. It gives neither experience nor time: the way costs the same as by the
/// warp list, and the time for hunting without the game client isn't renewed.
/// The deaths are reported by the <see cref="CharacterNotificationsPlugIn"/>, which knows the ones which don't count, e.g. in events.
/// </remarks>
[Guid("0C7B1B34-5D0E-4B2C-9C5D-6A1E4F7F2D93")]
[PlugIn]
[Display(Name = nameof(PlugInResources.FarmReturnPlugIn_Name), Description = nameof(PlugInResources.FarmReturnPlugIn_Description), ResourceType = typeof(PlugInResources))]
[ChatCommandHelp(Command)]
public sealed class FarmReturnPlugIn : IChatCommandPlugIn, IPeriodicTaskPlugIn, ISupportCustomConfiguration<FarmReturnConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <summary>
    /// The maximum length of the name of a place. It has to fit on a button.
    /// </summary>
    internal const int MaximumNameLength = 20;

    private const string Command = "/spot";
    private const string AddArgument = "add";
    private const string DeleteArgument = "del";
    private const string AutomaticArgument = "auto";

    /// <summary>
    /// The maximum distance to the place where the MU Helper was started. A character which is further away hunts somewhere else.
    /// </summary>
    private const int MaximumOriginDistance = 20;

    private static readonly TimeSpan TrackingInterval = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The time after which a character isn't hunting anymore. The game client stops the MU Helper when the character dies,
    /// which may be known to the server before the death is handled.
    /// </summary>
    private static readonly TimeSpan HuntingMemory = TimeSpan.FromSeconds(7);

    private static readonly TimeSpan HintDelay = TimeSpan.FromSeconds(8);

    private static readonly TimeSpan HintInterval = TimeSpan.FromDays(1);

    private readonly FarmReturnProcessor _processor;
    private readonly Lock _storeLock = new();
    private readonly ConcurrentDictionary<byte, DateTime> _trackedAt = new();
    private readonly ConcurrentDictionary<Guid, (DateTime At, bool ByPlayer)> _deaths = new();
    private readonly ConcurrentDictionary<Guid, DateTime[]> _automaticReturns = new();
    private readonly ConcurrentDictionary<Guid, bool> _sentBack = new();
    private readonly ConcurrentDictionary<string, DateTime> _hints = new(StringComparer.OrdinalIgnoreCase);

    private FarmReturnStore? _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="FarmReturnPlugIn"/> class.
    /// </summary>
    public FarmReturnPlugIn()
    {
        this._processor = new FarmReturnProcessor(this);
    }

    /// <summary>
    /// Gets the attribute which is granted to an account which bought the return to its hunting grounds.
    /// </summary>
    public static AttributeDefinition Status { get; } = new(new Guid("5B0F7C1D-8E7A-4C0F-8B64-2F9D3A6C71E5"), "Farm Return", "The flag, if the characters of an account can be sent back to their hunting grounds from outside of the game.");

    /// <inheritdoc />
    public FarmReturnConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    public string Key => Command;

    /// <inheritdoc />
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <summary>
    /// Gets the configuration.
    /// </summary>
    internal FarmReturnConfiguration Settings => this.Configuration ??= new FarmReturnConfiguration();

    /// <summary>
    /// Gets or sets the clock; tests replace it.
    /// </summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>
    /// Gets the current time.
    /// </summary>
    internal DateTime UtcNow => this.Clock.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Gets the active plugin.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <returns>The plugin; or <c>null</c>, if it isn't active.</returns>
    public static FarmReturnPlugIn? Get(IGameContext gameContext)
        => gameContext.PlugInManager.GetStrategy<IChatCommandPlugIn>(Command) as FarmReturnPlugIn;

    /// <inheritdoc />
    public object CreateDefaultConfig() => new FarmReturnConfiguration();

    /// <inheritdoc />
    public void ForceStart()
    {
        // The characters are checked every second, so there's nothing to start.
    }

    /// <inheritdoc />
    public async ValueTask ExecuteTaskAsync(GameContext gameContext)
    {
        if (gameContext is not IGameServerContext context)
        {
            return;
        }

        var now = this.UtcNow;
        var store = this.GetStore(context);
        if (now - this._trackedAt.GetValueOrDefault(context.Id) >= TrackingInterval)
        {
            this._trackedAt[context.Id] = now;
            foreach (var player in await context.GetPlayersAsync().ConfigureAwait(false))
            {
                Track(context, store, player, now, false);
                await this.ShowHintAsync(context, player, now).ConfigureAwait(false);
            }
        }

        await this._processor.ExecuteAsync(context, now).ConfigureAwait(false);
        await store.SaveAsync(now).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask HandleCommandAsync(Player player, string command)
    {
        if (player.GameContext is not IGameServerContext context || player.Account is not { } account || CreateCharacter(player) is not { } character)
        {
            return;
        }

        var store = this.GetStore(context);
        character = store.Find(character.CharacterId) ?? character;
        var arguments = command.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        switch (arguments.ElementAtOrDefault(1)?.ToLowerInvariant())
        {
            case AddArgument:
                await this.AddPlaceAsync(context, player, character, arguments.ElementAtOrDefault(2)).ConfigureAwait(false);
                break;
            case DeleteArgument:
                await this.DeletePlaceAsync(context, player, character, arguments.ElementAtOrDefault(2)).ConfigureAwait(false);
                break;
            case AutomaticArgument when !this.IsUnlocked(account):
                await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.FarmReturnAutomaticLocked)).ConfigureAwait(false);
                break;
            case AutomaticArgument:
                character = store.Update(character, current => current with { IsAutomatic = !current.IsAutomatic }, true);
                await ShowAutomaticAsync(player, character).ConfigureAwait(false);
                break;
            default:
                await ShowPlacesAsync(context, player, character).ConfigureAwait(false);
                break;
        }

        await store.SaveAsync(this.UtcNow).ConfigureAwait(false);
    }

    /// <summary>
    /// Saves the place where the character of the player stands.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="name">The name of the place. Without one, it's called like the map.</param>
    public async ValueTask SavePlaceAsync(Player player, string? name)
    {
        if (player.GameContext is not IGameServerContext context || player.Account is null || CreateCharacter(player) is not { } character)
        {
            return;
        }

        var store = this.GetStore(context);
        await this.AddPlaceAsync(context, player, store.Find(character.CharacterId) ?? character, name).ConfigureAwait(false);
        await store.SaveAsync(this.UtcNow).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets where the characters of an account are, and where their player can send them.
    /// </summary>
    /// <param name="context">The game server.</param>
    /// <param name="accountName">The login name of the account.</param>
    /// <returns>The characters which hunted already, the last one first.</returns>
    public async ValueTask<IReadOnlyList<FarmReturnInfo>> GetInfosAsync(IGameServerContext context, string accountName)
    {
        var store = this.GetStore(context);
        var characters = store.FindAll(accountName);
        if (characters.Count == 0 || await LoadAccountAsync(context, accountName).ConfigureAwait(false) is not { } account)
        {
            return [];
        }

        var saved = store.GetAccount(accountName);
        var isUnlocked = this.IsUnlocked(account);
        var freeReturnsLeft = Math.Max(0, this.Settings.FreeReturns - saved.FreeReturnsUsed);
        return characters
            .Where(character => account.Characters.Any(c => c.GetId() == character.CharacterId))
            .Select(character => this.CreateInfo(context, character, saved.ServerId, isUnlocked, freeReturnsLeft))
            .ToList();
    }

    /// <summary>
    /// Sends a character back, because its player asked for it outside of the game.
    /// </summary>
    /// <param name="context">The game server.</param>
    /// <param name="accountName">The login name of the account.</param>
    /// <param name="characterName">The name of the character.</param>
    /// <param name="placeNumber">The number of the place.</param>
    /// <param name="evenIfHunting">If set to <c>true</c>, it also goes there when it hunts at the moment.</param>
    /// <returns>The answer.</returns>
    public async ValueTask<FarmReturnAnswer> RequestReturnAsync(IGameServerContext context, string accountName, string characterName, int placeNumber, bool evenIfHunting)
    {
        var store = this.GetStore(context);
        var character = store.Find(accountName, characterName);
        var place = placeNumber == FarmReturnPlace.LastPlaceNumber
            ? character?.LastPlace
            : character?.Places.FirstOrDefault(p => p.Number == placeNumber);
        if (character is null || place is null)
        {
            return new(FarmReturnResult.UnknownPlace);
        }

        if (this._processor.Find(character.CharacterId) is { LeftAt: not null })
        {
            return new(FarmReturnResult.OnTheWay);
        }

        var now = this.UtcNow;
        var player = FindPlayer(context, character);
        var answer = player is null
            ? this.CheckSavedCharacter(context, await LoadAccountAsync(context, accountName).ConfigureAwait(false), character, now)
            : await this.CheckPlayerAsync(player, place, evenIfHunting).ConfigureAwait(false);
        if (answer.Result != FarmReturnResult.Accepted)
        {
            return answer;
        }

        var dueAt = now;
        if (this._deaths.TryGetValue(character.CharacterId, out var death) && death.ByPlayer)
        {
            var end = death.At + TimeSpan.FromSeconds(this.Settings.SecondsAfterPlayerKill);
            dueAt = end > now ? end : now;
        }

        this._processor.Add(new PendingReturn { ServerId = context.Id, Character = character, Place = place, DueAt = dueAt, EvenIfHunting = evenIfHunting });
        return new(FarmReturnResult.Accepted, (int)Math.Ceiling((dueAt - now).TotalSeconds));
    }

    /// <summary>
    /// Turns on or off that a character goes back by itself after a death.
    /// </summary>
    /// <param name="context">The game server.</param>
    /// <param name="accountName">The login name of the account.</param>
    /// <param name="characterName">The name of the character.</param>
    /// <param name="isOn">If set to <c>true</c>, it goes back by itself.</param>
    /// <returns><c>true</c>, if it was changed.</returns>
    public async ValueTask<bool> TrySetAutomaticAsync(IGameServerContext context, string accountName, string characterName, bool isOn)
    {
        var store = this.GetStore(context);
        if (store.Find(accountName, characterName) is not { } character)
        {
            return false;
        }

        if (isOn && !this.IsUnlocked(FindPlayer(context, character)?.Account ?? await LoadAccountAsync(context, accountName).ConfigureAwait(false)))
        {
            return false;
        }

        store.Update(character, current => current with { IsAutomatic = isOn }, true);
        await store.SaveAsync(this.UtcNow).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Finds a character in the game.
    /// </summary>
    /// <param name="context">The game server.</param>
    /// <param name="character">The character.</param>
    /// <returns>The player; or <c>null</c>, if the character isn't in the game.</returns>
    internal static Player? FindPlayer(IGameServerContext context, FarmCharacter character)
        => context.GetPlayerByCharacterName(character.CharacterName) is { SelectedCharacter: { } selected } player
            && selected.GetId() == character.CharacterId
            && !player.PlayerState.CurrentState.IsDisconnectedOrFinished()
                ? player
                : null;

    /// <summary>
    /// Loads an account which isn't in the game. It's only read.
    /// </summary>
    /// <param name="context">The game server.</param>
    /// <param name="loginName">The login name.</param>
    /// <returns>The account; or <c>null</c>, if it doesn't exist.</returns>
    internal static async ValueTask<Account?> LoadAccountAsync(IGameServerContext context, string loginName)
    {
        using var persistenceContext = context.PersistenceContextProvider.CreateNewPlayerContext(context.Configuration);
        return await persistenceContext.GetAccountByLoginNameAsync(loginName).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets the name of a place: the one which the player gave, or the one of the map.
    /// </summary>
    /// <param name="context">The game server.</param>
    /// <param name="place">The place.</param>
    /// <returns>The name.</returns>
    internal static string GetPlaceName(IGameServerContext context, FarmPlace place) => place.Name ?? GetMapName(context, place.MapNumber);

    /// <summary>
    /// Gets the file of the hunting grounds.
    /// </summary>
    /// <param name="context">The game server.</param>
    /// <returns>The file.</returns>
    internal FarmReturnStore GetStore(IGameServerContext context)
    {
        lock (this._storeLock)
        {
            if (this._store is null || this._store.DirectoryPath != this.Settings.DirectoryPath)
            {
                this._store = new FarmReturnStore(this.Settings.DirectoryPath, context.LoggerFactory.CreateLogger<FarmReturnStore>(), this.UtcNow);
            }

            return this._store;
        }
    }

    /// <summary>
    /// Is called when a character died outside of events and duels.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="byPlayer">If set to <c>true</c>, it was killed by another player.</param>
    /// <returns>What it means for the way back.</returns>
    internal FarmDeathOutcome OnDeath(Player player, bool byPlayer)
    {
        if (player.GameContext is not IGameServerContext context || player is OfflineStorePlayer || player.Account is not { IsBot: false } account || CreateCharacter(player) is not { } character)
        {
            return default;
        }

        var now = this.UtcNow;
        var store = this.GetStore(context);
        Track(context, store, player, now, true);
        var id = character.CharacterId;
        var way = this._processor.Cancel(id) is { LeftAt: not null } pending ? pending : null;
        this._deaths[id] = (now, byPlayer);
        var wasSentBack = this._sentBack.TryRemove(id, out _);
        var known = store.Find(id);

        // If it died on the way, it still wants to get to the same place.
        if (known is null || (way?.Place ?? known.LastPlace) is not { } place || (way is null && now - known.HuntedAtUtc > HuntingMemory))
        {
            // Its player played by hand.
            return new(null, wasSentBack);
        }

        this.RememberHint(player, now);
        var automaticReturns = this.GetAutomaticReturns(id, now);
        if (!known.IsAutomatic || !this.IsUnlocked(account) || automaticReturns.Length >= this.Settings.AutomaticReturnsPerHour)
        {
            return new(null, wasSentBack);
        }

        var seconds = byPlayer ? this.Settings.SecondsAfterPlayerKill : this.Settings.SecondsBeforeReturn;
        this._automaticReturns[id] = [.. automaticReturns, now];
        this._processor.Add(new PendingReturn { ServerId = context.Id, Character = known, Place = place, DueAt = now.AddSeconds(seconds), IsAutomatic = true, EndsWithGame = player is not OfflinePlayer });
        return new(seconds, wasSentBack);
    }

    /// <summary>
    /// Checks whether a character which isn't in the game can hunt on without its game client.
    /// </summary>
    /// <param name="context">The game server.</param>
    /// <param name="account">The saved account.</param>
    /// <param name="character">The character.</param>
    /// <param name="now">The current time in UTC.</param>
    /// <returns>The answer.</returns>
    internal FarmReturnAnswer CheckSavedCharacter(IGameServerContext context, Account? account, FarmCharacter character, DateTime now)
    {
        if (account is null || account.Characters.FirstOrDefault(c => c.GetId() == character.CharacterId) is not { } saved)
        {
            return new(FarmReturnResult.Failed);
        }

        if (account.State is AccountState.Banned or AccountState.TemporarilyBanned)
        {
            return new(FarmReturnResult.AccountInUse);
        }

        if (!this.HasReturn(account, now))
        {
            return new(FarmReturnResult.NotUnlocked);
        }

        if (saved.MuHelperConfiguration is null)
        {
            return new(FarmReturnResult.NoHelperSettings);
        }

        var helper = context.FeaturePlugIns.GetPlugIn<MuHelperFeaturePlugIn>()?.Configuration ?? new MuHelperConfiguration();
        var maximumTime = helper.GetMaximumOfflineSessionDuration(account);
        return maximumTime > TimeSpan.Zero && this.GetStore(context).GetAccount(account.LoginName).OfflineTime >= maximumTime
            ? new(FarmReturnResult.SessionTimeOver)
            : new(FarmReturnResult.Accepted);
    }

    /// <summary>
    /// Remembers that a character was sent back since its last death.
    /// </summary>
    /// <param name="characterId">The identifier of the character.</param>
    internal void OnSentBack(Guid characterId) => this._sentBack[characterId] = true;

    /// <summary>
    /// Is called when a character hunts again. Without the status, it was one of the returns to try it out.
    /// </summary>
    /// <param name="context">The game server.</param>
    /// <param name="account">The account.</param>
    /// <param name="pending">The way back.</param>
    internal void OnReturned(IGameServerContext context, Account? account, PendingReturn pending)
    {
        if (!this.IsUnlocked(account))
        {
            this.GetStore(context).UpdateAccount(pending.Character.LoginName, current => current with { FreeReturnsUsed = current.FreeReturnsUsed + 1 }, true);
        }
    }

    private static FarmCharacter? CreateCharacter(Player player)
        => player is { SelectedCharacter: { Name.Length: > 0 } character, Account.LoginName: { Length: > 0 } loginName }
            ? new FarmCharacter(character.GetId(), loginName, character.Name)
            : null;

    private static string GetMapName(IGameServerContext context, short mapNumber)
        => context.Configuration.Maps.FirstOrDefault(map => map.Number == mapNumber)?.Name.ValueInNeutralLanguage ?? mapNumber.ToString(CultureInfo.InvariantCulture);

    private static FarmReturnPlace ToPublicPlace(IGameServerContext context, FarmPlace place)
        => new(place.Number, GetPlaceName(context, place), GetMapName(context, place.MapNumber), place.X, place.Y);

    /// <summary>
    /// Remembers where a character hunts.
    /// </summary>
    /// <param name="context">The game server.</param>
    /// <param name="store">The file of the hunting grounds.</param>
    /// <param name="player">The player.</param>
    /// <param name="now">The current time in UTC.</param>
    /// <param name="isDying">If set to <c>true</c>, it just died there.</param>
    private static void Track(IGameServerContext context, FarmReturnStore store, Player player, DateTime now, bool isDying)
    {
        if (player is OfflineStorePlayer
            || player.Account is not { IsBot: false, IsTemplate: false } account
            || CreateCharacter(player) is not { } character
            || player.PlayerState.CurrentState.IsDisconnectedOrFinished())
        {
            return;
        }

        var offlinePlayer = player as OfflinePlayer;
        var isHunting = CharactersAfterRestart.IsHunting(player);
        if (isHunting || store.IsKnownAccount(account.LoginName))
        {
            store.UpdateAccount(
                account.LoginName,
                current => offlinePlayer is null
                    ? current with { ServerId = context.Id, OfflineTime = TimeSpan.Zero, ClientIpAddress = (player as IHasIpAddress)?.IpAddress ?? current.ClientIpAddress }
                    : current with { ServerId = context.Id, OfflineTime = DateTime.UtcNow - offlinePlayer.StartTimestamp, ClientIpAddress = offlinePlayer.ClientIpAddress },
                false);
        }

        if (!isHunting
            || offlinePlayer is { WayToHuntingGround: not null }
            || (!isDying && (!player.IsAlive || player.PlayerState.CurrentState != PlayerState.EnteredWorld))
            || player is not { CurrentMiniGame: null, DuelRoom: null, OlympiadReturn: null, CurrentMap: { } map }
            || player.IsAtSafezone())
        {
            return;
        }

        var point = GetHuntingPoint(player, map);
        store.Update(character, current => current with { LastPlace = new FarmPlace(FarmReturnPlace.LastPlaceNumber, null, map.Definition.Number, point.X, point.Y), HuntedAtUtc = now }, false);
    }

    /// <summary>
    /// Gets the point around which the character hunts. It's where the hunting was started, unless the character hunts wherever it gets.
    /// </summary>
    private static Point GetHuntingPoint(Player player, GameMap map)
    {
        Point? origin = player switch
        {
            OfflinePlayer offlinePlayer => offlinePlayer.HuntingOrigin,
            { MuHelper.StartedAtUtc: not null, MuHelperSettings.ReturnToOriginalPosition: true } => player.MuHelper.Origin,
            _ => null,
        };
        return origin is { } point
            && point.EuclideanDistanceTo(player.Position) <= MaximumOriginDistance
            && map.Terrain.WalkMap[point.X, point.Y]
            && !map.Terrain.SafezoneMap[point.X, point.Y]
                ? point
                : player.Position;
    }

    private static ValueTask ShowAutomaticAsync(Player player, FarmCharacter character)
        => player.ShowLocalizedBlueMessageAsync(character.IsAutomatic ? nameof(PlayerMessage.FarmReturnAutomaticOn) : nameof(PlayerMessage.FarmReturnAutomaticOff));

    private static async ValueTask ShowPlacesAsync(IGameServerContext context, Player player, FarmCharacter character)
    {
        if (character.Places.Count == 0)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.FarmReturnNoPlaces)).ConfigureAwait(false);
        }

        for (var i = 0; i < character.Places.Count; i++)
        {
            var place = character.Places[i];
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.FarmReturnPlace), i + 1, GetPlaceName(context, place), GetMapName(context, place.MapNumber), place.X, place.Y).ConfigureAwait(false);
        }

        await ShowAutomaticAsync(player, character).ConfigureAwait(false);
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.FarmReturnHelp)).ConfigureAwait(false);
    }

    private bool IsUnlocked(Account? account) => account?.GetAccountAttributeValue(Status, this.UtcNow) > 0;

    /// <summary>
    /// Determines whether the account bought the return, or can still try it out.
    /// </summary>
    private bool HasReturn(Account account, DateTime now)
        => account.GetAccountAttributeValue(Status, now) > 0
            || this._store?.GetAccount(account.LoginName).FreeReturnsUsed < this.Settings.FreeReturns;

    private FarmCharacterState GetState(Player? player, FarmCharacter character)
        => this._processor.Find(character.CharacterId) is not null
            ? FarmCharacterState.Returning
            : player switch
            {
                null => FarmCharacterState.NotInGame,
                { IsAlive: true } when CharactersAfterRestart.IsHunting(player) => player is OfflinePlayer ? FarmCharacterState.HuntingOffline : FarmCharacterState.Hunting,
                _ => FarmCharacterState.Idle,
            };

    private FarmReturnInfo CreateInfo(IGameServerContext context, FarmCharacter character, byte serverId, bool isUnlocked, int freeReturnsLeft)
    {
        var player = FindPlayer(context, character);
        var places = character.Places.Select(place => ToPublicPlace(context, place));
        return new FarmReturnInfo(
            serverId,
            character.CharacterName,
            this.GetState(player, character),
            player?.CurrentMap?.Definition.Name.ValueInNeutralLanguage,
            character.HuntedAtUtc,
            character.LastPlace is { } lastPlace ? [ToPublicPlace(context, lastPlace), .. places] : [.. places],
            isUnlocked,
            freeReturnsLeft,
            character.IsAutomatic,
            Math.Max(0, this.Settings.AutomaticReturnsPerHour - this.GetAutomaticReturns(character.CharacterId, this.UtcNow).Length));
    }

    private async ValueTask<FarmReturnAnswer> CheckPlayerAsync(Player player, FarmPlace place, bool evenIfHunting)
    {
        if (player.Account is not { } account || !this.HasReturn(account, this.UtcNow))
        {
            return new(FarmReturnResult.NotUnlocked);
        }

        if (!player.IsAlive || player.PlayerState.CurrentState == PlayerState.ChangingMap)
        {
            // It just died, so it's checked when it's back in the town.
            return new(FarmReturnResult.Accepted);
        }

        if (!evenIfHunting && CharactersAfterRestart.IsHunting(player))
        {
            return new(FarmReturnResult.AlreadyHunting);
        }

        return FarmReturnProcessor.IsBusy(player) || player is OfflineStorePlayer
            ? new(FarmReturnResult.Busy)
            : (await FarmPlaceRules.CheckAsync(player, place, this.Settings).ConfigureAwait(false)).Answer;
    }

    private DateTime[] GetAutomaticReturns(Guid characterId, DateTime now)
        => [.. (this._automaticReturns.GetValueOrDefault(characterId) ?? []).Where(at => now - at < TimeSpan.FromHours(1))];

    private async ValueTask AddPlaceAsync(IGameServerContext context, Player player, FarmCharacter character, string? name)
    {
        if (character.Places.Count >= this.Settings.MaximumPlaces)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.FarmReturnTooManyPlaces), this.Settings.MaximumPlaces).ConfigureAwait(false);
            return;
        }

        if (FarmPlaceRules.CheckCurrentPlace(player, this.Settings) is var result and not FarmReturnResult.Accepted)
        {
            await player.ShowLocalizedBlueMessageAsync(result == FarmReturnResult.NearBoss ? nameof(PlayerMessage.FarmReturnNearBoss) : nameof(PlayerMessage.FarmReturnNotHere)).ConfigureAwait(false);
            return;
        }

        name = string.Concat((name ?? string.Empty).Where(c => !char.IsControl(c))).Trim();
        if (name.Length > MaximumNameLength)
        {
            name = name[..MaximumNameLength].TrimEnd();
        }

        var place = new FarmPlace(character.LastPlaceNumber + 1, name.Length == 0 ? null : name, player.CurrentMap!.Definition.Number, player.Position.X, player.Position.Y);
        this.GetStore(context).Update(character, current => current with { Places = [.. current.Places, place], LastPlaceNumber = place.Number }, true);
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.FarmReturnPlaceSaved), GetPlaceName(context, place), place.X, place.Y).ConfigureAwait(false);
    }

    private async ValueTask DeletePlaceAsync(IGameServerContext context, Player player, FarmCharacter character, string? number)
    {
        if (!int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index < 1 || index > character.Places.Count)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.FarmReturnUnknownPlace)).ConfigureAwait(false);
            return;
        }

        var place = character.Places[index - 1];
        this.GetStore(context).Update(character, current => current with { Places = [.. current.Places.Where(p => p.Number != place.Number)] }, true);
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.FarmReturnPlaceDeleted), GetPlaceName(context, place)).ConfigureAwait(false);
    }

    /// <summary>
    /// Remembers to tell a player about the messages in Telegram, at most once a day.
    /// </summary>
    private void RememberHint(Player player, DateTime now)
    {
        if (this.Settings.ShowHint
            && player is not OfflinePlayer
            && player.Account?.LoginName is { } loginName
            && now - this._hints.GetValueOrDefault(loginName) >= HintInterval)
        {
            this._hints[loginName] = now;
        }
    }

    /// <summary>
    /// Tells a player who died while hunting about the messages in Telegram, as soon as the character is back in the town.
    /// </summary>
    private async ValueTask ShowHintAsync(IGameServerContext context, Player player, DateTime now)
    {
        if (player is OfflinePlayer
            || player.Account is not { } account
            || player.PlayerState.CurrentState != PlayerState.EnteredWorld
            || !this._hints.TryGetValue(account.LoginName, out var diedAt)
            || now - diedAt < HintDelay
            || now - diedAt >= HintDelay + TrackingInterval)
        {
            return;
        }

        var links = new AccountLinkService(() => context.PersistenceContextProvider.CreateNewPlayerContext(context.Configuration));
        if (await links.GetLinkAsync(account.GetId(), AccountLinkService.TelegramProvider).ConfigureAwait(false) is null)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.FarmReturnHint)).ConfigureAwait(false);
        }
    }
}
