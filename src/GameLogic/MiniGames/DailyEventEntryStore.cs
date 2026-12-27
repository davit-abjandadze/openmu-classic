// <copyright file="DailyEventEntryStore.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.MiniGames;

using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nito.AsyncEx;

/// <summary>
/// Keeps the entries of the current day into the mini games which are limited per day and IP address,
/// see <see cref="EventAccountsPerIpConfiguration.MaximumEntriesPerIpAndDay"/>.
/// </summary>
/// <remarks>
/// The entries are written to a file with every entry instead of only at the shutdown, so that neither a restart
/// nor a crash of the server gives them back. Entries of former days are dropped with the next entry.
/// </remarks>
internal sealed class DailyEventEntryStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    private readonly object _syncRoot = new();
    private readonly AsyncLock _saveLock = new();
    private readonly List<Entry> _entries = [];
    private readonly string? _path;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DailyEventEntryStore"/> class and loads the saved entries.
    /// </summary>
    /// <param name="path">The path of the file; or <c>null</c>, if the entries are only kept in memory.</param>
    /// <param name="logger">The logger.</param>
    internal DailyEventEntryStore(string? path, ILogger logger)
    {
        this._path = path is null ? null : Path.GetFullPath(path);
        this._logger = logger;
        this.Load();
    }

    /// <summary>
    /// Counts the entries of an IP address and those of an account, and returns the higher number.
    /// So an account doesn't get new entries by changing its IP address.
    /// </summary>
    /// <param name="type">The type of the mini game.</param>
    /// <param name="day">The day, see <see cref="MiniGameDailyEntry.GetDay"/>.</param>
    /// <param name="ipAddress">The IP address.</param>
    /// <param name="loginName">The login name of the account.</param>
    /// <returns>The number of used entries.</returns>
    internal int Count(MiniGameType type, int day, string ipAddress, string loginName)
    {
        lock (this._syncRoot)
        {
            return this.CountUnlocked(type, day, ipAddress, loginName);
        }
    }

    /// <summary>
    /// Adds an entry, if there is one left.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="maximum">The maximum number of entries per IP address and per account.</param>
    /// <returns><c>true</c>, if the entry was added; <c>false</c>, if all entries of the day are used up.</returns>
    internal async ValueTask<bool> TryAddAsync(Entry entry, int maximum)
    {
        lock (this._syncRoot)
        {
            if (this.CountUnlocked(entry.Event, entry.Day, entry.IpAddress, entry.Account) >= maximum)
            {
                return false;
            }

            this._entries.RemoveAll(e => e.Day < entry.Day);
            this._entries.Add(entry);
        }

        await this.SaveAsync().ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Removes an entry again, e.g. when the player didn't get in after all.
    /// </summary>
    /// <param name="entry">The entry.</param>
    internal async ValueTask RemoveAsync(Entry entry)
    {
        lock (this._syncRoot)
        {
            if (!this._entries.Remove(entry))
            {
                return;
            }
        }

        await this.SaveAsync().ConfigureAwait(false);
    }

    private int CountUnlocked(MiniGameType type, int day, string ipAddress, string loginName)
    {
        var entriesOfIp = 0;
        var entriesOfAccount = 0;
        foreach (var entry in this._entries)
        {
            if (entry.Event != type || entry.Day != day)
            {
                continue;
            }

            entriesOfIp += entry.IpAddress == ipAddress ? 1 : 0;
            entriesOfAccount += string.Equals(entry.Account, loginName, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }

        return Math.Max(entriesOfIp, entriesOfAccount);
    }

    private async ValueTask SaveAsync()
    {
        if (this._path is null)
        {
            return;
        }

        try
        {
            using var l = await this._saveLock.LockAsync().ConfigureAwait(false);
            Entry[] entries;
            lock (this._syncRoot)
            {
                entries = this._entries.ToArray();
            }

            Directory.CreateDirectory(Path.GetDirectoryName(this._path)!);

            // Written to a temporary file first, so that a crash while writing doesn't destroy the last saved state.
            var temporaryPath = this._path + ".tmp";
            await using (var stream = File.Create(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(stream, entries, SerializerOptions).ConfigureAwait(false);
                stream.Flush(true);
            }

            File.Move(temporaryPath, this._path, true);
        }
        catch (Exception ex)
        {
            this._logger.LogError(ex, "Couldn't save the event entries of the day to {Path}. They count until the next restart.", this._path);
        }
    }

    private void Load()
    {
        if (this._path is null)
        {
            return;
        }

        try
        {
            if (!File.Exists(this._path))
            {
                return;
            }

            this._entries.AddRange(JsonSerializer.Deserialize<Entry[]>(File.ReadAllText(this._path), SerializerOptions) ?? []);
            this._logger.LogInformation("Loaded {Count} event entries of the day from {Path}.", this._entries.Count, this._path);
        }
        catch (Exception ex)
        {
            this._logger.LogError(ex, "Couldn't load the event entries of the day from {Path}, so the counting starts again.", this._path);
        }
    }

    /// <summary>
    /// The entry of a player into a mini game.
    /// </summary>
    /// <param name="Event">The type of the mini game.</param>
    /// <param name="Day">The day, see <see cref="MiniGameDailyEntry.GetDay"/>.</param>
    /// <param name="IpAddress">The IP address of the player.</param>
    /// <param name="Account">The login name of the account.</param>
    /// <param name="Character">The name of the character, only for people who read the file.</param>
    /// <param name="EnteredAtUtc">The time of the entry.</param>
    internal sealed record Entry(MiniGameType Event, int Day, string IpAddress, string Account, string? Character, DateTime EnteredAtUtc);
}
