// <copyright file="EventAccountsPerIpPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.MiniGames;

using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Limits the accounts of one IP address which take part in the same event, e.g. the Devil Square, the Blood Castle
/// or the Team vs Team (by default to one). As soon as an account entered a run of an event, another account of the
/// same IP address can't enter it anymore, even after the first account left it again.
/// </summary>
/// <remarks>
/// <para>
/// All runs of an event which are running at the same time count together, e.g. the Devil Squares of all levels
/// and of all game servers: in the all-in-one deployment, the game servers of the process share the plugin instance.
/// Otherwise, only the own game server counts.
/// </para>
/// <para>
/// The Devil Square, the Blood Castle and the Chaos Castle can be limited per day instead, see
/// <see cref="EventAccountsPerIpConfiguration.MaximumEntriesPerIpAndDay"/>: then every IP address has a number of
/// entries per day into each of them, no matter with which of its accounts, and also at the same time.
/// </para>
/// <para>
/// The same account may enter again, e.g. after it died or with another character.
/// Server-side bots have no IP address, so they're not limited.
/// The remembered entrants are lost when the plugin is recreated, e.g. after a change of its configuration.
/// </para>
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.EventAccountsPerIpPlugIn_Name), Description = nameof(PlugInResources.EventAccountsPerIpPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("A872881A-B085-4966-A2D1-B4F2AA159EB0")]
public class EventAccountsPerIpPlugIn : IMiniGameEnteringPlugIn, ISupportCustomConfiguration<EventAccountsPerIpConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <summary>
    /// The entrants by the run of an event, e.g. by <see cref="MiniGameContext"/>.
    /// A run which isn't referenced anymore elsewhere is dropped together with its entrants.
    /// </summary>
    private readonly ConditionalWeakTable<object, EventRunEntrants> _runs = new();

    private readonly object _syncRoot = new();

    private DailyEventEntryStore? _dailyEntries;

    /// <inheritdoc />
    public EventAccountsPerIpConfiguration? Configuration { get; set; }

    /// <summary>
    /// Gets the number of entries per day into each of the limited mini games; 0 or less, if they aren't limited per day.
    /// </summary>
    internal int MaximumEntriesPerDay => this.Configuration?.MaximumEntriesPerIpAndDay ?? 0;

    /// <summary>
    /// Gets the active instance of the plugin, which events other than the mini games use to admit their players.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <returns>The active instance, or <c>null</c>.</returns>
    /// <remarks>
    /// It's the instance of the plugin point, which the game servers of the process share.
    /// The feature plugins, in contrast, are created per game server.
    /// </remarks>
    public static EventAccountsPerIpPlugIn? GetActive(IGameContext gameContext)
        => gameContext.PlugInManager.GetActivePlugInsOf<IMiniGameEnteringPlugIn>().OfType<EventAccountsPerIpPlugIn>().FirstOrDefault();

    /// <summary>
    /// Gets the active instance of the plugin, if it limits the entries per day into the mini games of the specified type.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="type">The type of the mini game.</param>
    /// <returns>The active instance; or <c>null</c>, if each account enters the mini game once per day (see <see cref="MiniGameDailyEntry"/>)
    /// or as often as it wants (see <see cref="AreEntriesUnlimited"/>).</returns>
    public static EventAccountsPerIpPlugIn? GetDailyLimit(IGameContext gameContext, MiniGameType type)
        => GetActive(gameContext) is { } plugIn && plugIn.IsLimitedPerDay(type) ? plugIn : null;

    /// <summary>
    /// Determines whether everyone can enter the mini games of the specified type as often as wanted,
    /// see <see cref="EventAccountsPerIpConfiguration.UnlimitedEntries"/>.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="type">The type of the mini game.</param>
    /// <returns><c>true</c>, if there is neither a limit per day nor per IP address; otherwise, <c>false</c>.</returns>
    public static bool AreEntriesUnlimited(IGameContext gameContext, MiniGameType type)
        => GetActive(gameContext) is { } plugIn && plugIn.IsUnlimited(type);

    /// <inheritdoc />
    public object CreateDefaultConfig() => new EventAccountsPerIpConfiguration();

    /// <inheritdoc />
    public async ValueTask MiniGameEnteringAsync(Player player, MiniGameContext miniGame, CancelEventArgs eventArgs)
    {
        if (this.IsUnlimited(miniGame.Definition.Type))
        {
            return;
        }

        if (this.IsLimitedPerDay(miniGame.Definition.Type))
        {
            if (!await this.TryAdmitForDayAsync(player, miniGame, DateTime.UtcNow).ConfigureAwait(false))
            {
                eventArgs.Cancel = true;
            }

            return;
        }

        var isAdmitted = await this.TryAdmitAsync(
                player,
                miniGame.Definition.Type,
                miniGame,
                () => miniGame.State is MiniGameState.Open or MiniGameState.Closed or MiniGameState.Playing)
            .ConfigureAwait(false);
        if (!isAdmitted)
        {
            eventArgs.Cancel = true;
        }
    }

    /// <summary>
    /// Tries to admit the player to a run of an event. It fails, if the maximum number of other accounts of the
    /// IP address of the player already entered a running run of the same event; the player is then told why.
    /// Otherwise, the account of the player is remembered as an entrant of the run.
    /// </summary>
    /// <param name="player">The player which enters the event.</param>
    /// <param name="eventKey">The key of the event, which is equal for all of its runs, e.g. the <see cref="MiniGameType"/>.</param>
    /// <param name="run">The run of the event, e.g. the <see cref="MiniGameContext"/>.</param>
    /// <param name="isRunning">Determines whether the run is still running, so that its entrants count.
    /// It's called while holding a lock and must return immediately.</param>
    /// <returns><c>true</c>, if the player was admitted; otherwise, <c>false</c>.</returns>
    public async ValueTask<bool> TryAdmitAsync(Player player, object eventKey, object run, Func<bool> isRunning)
    {
        if ((player as IHasIpAddress)?.IpAddress is not { Length: > 0 } ipAddress
            || player.Account?.LoginName is not { Length: > 0 } loginName)
        {
            return true;
        }

        var maximumAccounts = Math.Max(1, this.Configuration?.MaximumAccountsPerIp ?? 1);
        HashSet<string> otherAccounts;
        lock (this._syncRoot)
        {
            otherAccounts = this.GetOtherAccounts(eventKey, ipAddress, loginName);
            if (otherAccounts.Count < maximumAccounts)
            {
                this._runs.GetValue(run, _ => new EventRunEntrants(eventKey, isRunning)).Add(ipAddress, loginName);
                return true;
            }
        }

        player.Logger.LogInformation(
            "Account '{LoginName}' wasn't admitted to {EventKey}, because the account(s) {OtherAccounts} of its IP address '{IpAddress}' already entered it.",
            loginName,
            eventKey,
            string.Join(", ", otherAccounts),
            ipAddress);
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.EventEnteredByOtherAccountOfIp)).ConfigureAwait(false);
        return false;
    }

    /// <summary>
    /// Determines whether the player can enter a mini game which is limited per day,
    /// because an entry of its IP address and account is left, or because it's still an entrant of a running game.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="type">The type of the mini game.</param>
    /// <param name="utcNow">The current point in time, in UTC.</param>
    /// <param name="companions">The players which enter before it with the same request, i.e. the other members of its party.
    /// Those of the same IP address need an entry as well.</param>
    /// <returns><c>true</c>, if the player can enter; otherwise, <c>false</c>.</returns>
    internal bool HasEntryLeft(Player player, MiniGameType type, DateTime utcNow, IEnumerable<Player>? companions = null)
    {
        if (GetIdentity(player) is not { } identity || this.IsEntrantOfRunningGame(type, identity.LoginName))
        {
            return true;
        }

        var companionsOfIp = companions?.Count(c => GetIdentity(c) is { } other
                                                    && other.IpAddress == identity.IpAddress
                                                    && !this.IsEntrantOfRunningGame(type, other.LoginName)) ?? 0;
        var day = MiniGameDailyEntry.GetDay(player.GameContext.ServerTimeZone, utcNow);
        return this.GetDailyEntries(player.GameContext).Count(type, day, identity.IpAddress, identity.LoginName) + companionsOfIp < this.MaximumEntriesPerDay;
    }

    /// <summary>
    /// Gets the reason why a player without an entry left can't enter.
    /// </summary>
    /// <param name="player">The player which is told the reason.</param>
    /// <param name="eventName">The name of the event.</param>
    /// <returns>The reason.</returns>
    internal string GetNoEntryLeftMessage(Player player, LocalizedString eventName)
        => player.GetLocalizedMessage(nameof(PlayerMessage.MiniGameNoEntryLeftTodayFormat), eventName, this.MaximumEntriesPerDay);

    /// <summary>
    /// Gives the entry of the day back, because the player didn't get into the mini game after all,
    /// e.g. since another member of its party was refused.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="miniGame">The mini game.</param>
    internal async ValueTask CancelEntryAsync(Player player, MiniGameContext miniGame)
    {
        DailyEventEntryStore.Entry? entry = null;
        lock (this._syncRoot)
        {
            if (GetIdentity(player) is { } identity && this._runs.TryGetValue(miniGame, out var entrants))
            {
                entry = entrants.RemoveDailyEntry(identity.LoginName);
            }
        }

        if (entry is not null)
        {
            await this.GetDailyEntries(player.GameContext).RemoveAsync(entry).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Tries to admit the player to a mini game which is limited per day, and counts the entry.
    /// An account which returns to a game which it entered before doesn't need another entry.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="miniGame">The mini game.</param>
    /// <param name="utcNow">The current point in time, in UTC.</param>
    /// <returns><c>true</c>, if the player was admitted; otherwise, <c>false</c>.</returns>
    internal async ValueTask<bool> TryAdmitForDayAsync(Player player, MiniGameContext miniGame, DateTime utcNow)
    {
        if (GetIdentity(player) is not { } identity)
        {
            return true;
        }

        var type = miniGame.Definition.Type;
        EventRunEntrants entrants;
        lock (this._syncRoot)
        {
            entrants = this._runs.GetValue(miniGame, _ => new EventRunEntrants(type, () => miniGame.State is MiniGameState.Open or MiniGameState.Closed or MiniGameState.Playing));
            if (entrants.HasDailyEntry(identity.LoginName))
            {
                return true;
            }
        }

        var day = MiniGameDailyEntry.GetDay(player.GameContext.ServerTimeZone, utcNow);
        var entry = new DailyEventEntryStore.Entry(type, day, identity.IpAddress, identity.LoginName, player.SelectedCharacter?.Name, utcNow);
        if (await this.GetDailyEntries(player.GameContext).TryAddAsync(entry, this.MaximumEntriesPerDay).ConfigureAwait(false))
        {
            lock (this._syncRoot)
            {
                entrants.AddDailyEntry(entry);
            }

            return true;
        }

        player.Logger.LogInformation(
            "Account '{LoginName}' wasn't admitted to {EventKey}, because the {Maximum} entries of the day of its IP address '{IpAddress}' or account are used up.",
            identity.LoginName,
            type,
            this.MaximumEntriesPerDay,
            identity.IpAddress);
        await player.ShowBlueMessageAsync(this.GetNoEntryLeftMessage(player, miniGame.Definition.Name)).ConfigureAwait(false);
        return false;
    }

    private static (string IpAddress, string LoginName)? GetIdentity(Player player)
        => (player as IHasIpAddress)?.IpAddress is { Length: > 0 } ipAddress && player.Account?.LoginName is { Length: > 0 } loginName
            ? (ipAddress, loginName)
            : null;

    private bool IsLimitedPerDay(MiniGameType type)
        => this.MaximumEntriesPerDay > 0 && MiniGameEntryStats.GetEntryDayAttribute(type) is not null;

    private bool IsUnlimited(MiniGameType type)
        => this.MaximumEntriesPerDay < 0 && MiniGameEntryStats.GetEntryDayAttribute(type) is not null;

    private DailyEventEntryStore GetDailyEntries(IGameContext gameContext)
    {
        lock (this._syncRoot)
        {
            return this._dailyEntries ??= new DailyEventEntryStore(
                this.Configuration?.EntriesDirectoryPath is { } directory && !string.IsNullOrWhiteSpace(directory) ? Path.Combine(directory, "event-entries.json") : null,
                gameContext.LoggerFactory.CreateLogger<DailyEventEntryStore>());
        }
    }

    private bool IsEntrantOfRunningGame(MiniGameType type, string loginName)
    {
        lock (this._syncRoot)
        {
            return this._runs.Any(r => Equals(r.Value.EventKey, type) && r.Value.IsRunning() && r.Value.HasDailyEntry(loginName));
        }
    }

    private HashSet<string> GetOtherAccounts(object eventKey, string ipAddress, string loginName)
    {
        var accounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, entrants) in this._runs)
        {
            if (Equals(entrants.EventKey, eventKey) && entrants.IsRunning())
            {
                accounts.UnionWith(entrants.GetAccounts(ipAddress));
            }
        }

        accounts.Remove(loginName);
        return accounts;
    }

    /// <summary>
    /// The accounts which entered a run of an event, by their IP address.
    /// </summary>
    private sealed class EventRunEntrants
    {
        private readonly Dictionary<string, HashSet<string>> _accountsByIpAddress = new();

        private readonly Dictionary<string, DailyEventEntryStore.Entry> _dailyEntries = new(StringComparer.OrdinalIgnoreCase);

        private readonly Func<bool> _isRunning;

        public EventRunEntrants(object eventKey, Func<bool> isRunning)
        {
            this.EventKey = eventKey;
            this._isRunning = isRunning;
        }

        public object EventKey { get; }

        public bool IsRunning() => this._isRunning();

        public void Add(string ipAddress, string loginName)
        {
            if (!this._accountsByIpAddress.TryGetValue(ipAddress, out var accounts))
            {
                accounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                this._accountsByIpAddress.Add(ipAddress, accounts);
            }

            accounts.Add(loginName);
        }

        public IEnumerable<string> GetAccounts(string ipAddress)
            => this._accountsByIpAddress.TryGetValue(ipAddress, out var accounts) ? accounts : [];

        public void AddDailyEntry(DailyEventEntryStore.Entry entry) => this._dailyEntries[entry.Account] = entry;

        /// <summary>
        /// Determines whether the entry of the account was counted for this run already, also with another IP address.
        /// </summary>
        /// <param name="loginName">The login name of the account.</param>
        /// <returns><c>true</c>, if the account can return without another entry; otherwise, <c>false</c>.</returns>
        public bool HasDailyEntry(string loginName) => this._dailyEntries.ContainsKey(loginName);

        /// <summary>
        /// Removes the counted entry of the account.
        /// </summary>
        /// <param name="loginName">The login name of the account.</param>
        /// <returns>The counted entry; or <c>null</c>.</returns>
        public DailyEventEntryStore.Entry? RemoveDailyEntry(string loginName)
            => this._dailyEntries.Remove(loginName, out var entry) ? entry : null;
    }
}
