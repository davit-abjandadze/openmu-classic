// <copyright file="FarmReturnStore.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.FarmReturn;

using System.IO;
using System.Text.Json;
using System.Threading;
using Nito.AsyncEx;

/// <summary>
/// Keeps the hunting grounds of the characters in a file, so that they survive a restart.
/// </summary>
/// <remarks>
/// It's not a part of the database, because it changes every few seconds while a character hunts, also when its account is
/// in use. What a player decides is written at once. Where the characters hunt is written at most once a minute.
/// Deleting the file while the server is stopped forgets the places, but not who bought the return to them.
/// </remarks>
internal sealed class FarmReturnStore
{
    /// <summary>
    /// The time after which a character which didn't hunt anymore is forgotten, if its player saved no places.
    /// </summary>
    private static readonly TimeSpan UnusedTime = TimeSpan.FromDays(60);

    private static readonly TimeSpan TrackingSaveInterval = TimeSpan.FromMinutes(1);

    private readonly Lock _lock = new();
    private readonly AsyncLock _saveLock = new();
    private readonly Dictionary<Guid, FarmCharacter> _characters = [];
    private readonly Dictionary<string, FarmAccount> _accounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger _logger;

    private bool _hasDecisions;
    private bool _hasTracking;
    private DateTime _savedAt;

    /// <summary>
    /// Initializes a new instance of the <see cref="FarmReturnStore"/> class and loads the file.
    /// </summary>
    /// <param name="directoryPath">The path of the directory of the file. If it's empty, everything is forgotten with the end of the server.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="now">The current time in UTC.</param>
    internal FarmReturnStore(string directoryPath, ILogger logger, DateTime now)
    {
        this.DirectoryPath = directoryPath;
        this._logger = logger;
        this._savedAt = now;
        this.Load(now);
    }

    /// <summary>
    /// Gets the configured path of the directory of the file.
    /// </summary>
    internal string DirectoryPath { get; }

    private string? FilePath => string.IsNullOrWhiteSpace(this.DirectoryPath) ? null : Path.GetFullPath(Path.Combine(this.DirectoryPath, "farm-return.json"));

    /// <summary>
    /// Gets what is known about a character.
    /// </summary>
    /// <param name="characterId">The identifier of the character.</param>
    /// <returns>The character; or <c>null</c>, if it didn't hunt yet.</returns>
    internal FarmCharacter? Find(Guid characterId)
    {
        lock (this._lock)
        {
            return this._characters.GetValueOrDefault(characterId);
        }
    }

    /// <summary>
    /// Gets what is known about a character.
    /// </summary>
    /// <param name="loginName">The login name of its account.</param>
    /// <param name="characterName">The name of the character.</param>
    /// <returns>The character; or <c>null</c>, if it didn't hunt yet.</returns>
    internal FarmCharacter? Find(string loginName, string characterName)
    {
        lock (this._lock)
        {
            // A deleted character may have had the same name.
            return this._characters.Values
                .Where(character => string.Equals(character.LoginName, loginName, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(character.CharacterName, characterName, StringComparison.OrdinalIgnoreCase))
                .MaxBy(character => character.HuntedAtUtc);
        }
    }

    /// <summary>
    /// Gets what is known about the characters of an account.
    /// </summary>
    /// <param name="loginName">The login name of the account.</param>
    /// <returns>The characters, the one which hunted last first.</returns>
    internal IReadOnlyList<FarmCharacter> FindAll(string loginName)
    {
        lock (this._lock)
        {
            return this._characters.Values
                .Where(character => string.Equals(character.LoginName, loginName, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(character => character.HuntedAtUtc)
                .ToList();
        }
    }

    /// <summary>
    /// Gets what is known about an account.
    /// </summary>
    /// <param name="loginName">The login name.</param>
    /// <returns>The account.</returns>
    internal FarmAccount GetAccount(string loginName)
    {
        lock (this._lock)
        {
            return this._accounts.GetValueOrDefault(loginName) ?? new FarmAccount(loginName);
        }
    }

    /// <summary>
    /// Determines whether anything is known about an account.
    /// </summary>
    /// <param name="loginName">The login name.</param>
    /// <returns><c>true</c>, if one of its characters hunted.</returns>
    internal bool IsKnownAccount(string loginName)
    {
        lock (this._lock)
        {
            return this._accounts.ContainsKey(loginName);
        }
    }

    /// <summary>
    /// Changes a character.
    /// </summary>
    /// <param name="character">The character as it is, if it's not known yet.</param>
    /// <param name="change">The change.</param>
    /// <param name="isDecision">If set to <c>true</c>, the player decided it, so it's written at once.</param>
    /// <returns>The changed character.</returns>
    internal FarmCharacter Update(FarmCharacter character, Func<FarmCharacter, FarmCharacter> change, bool isDecision)
    {
        lock (this._lock)
        {
            var current = this._characters.GetValueOrDefault(character.CharacterId) ?? character;
            var changed = change(current with { LoginName = character.LoginName, CharacterName = character.CharacterName });
            this._characters[character.CharacterId] = changed;
            this._hasDecisions |= isDecision;
            this._hasTracking = true;
            return changed;
        }
    }

    /// <summary>
    /// Changes an account.
    /// </summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="change">The change.</param>
    /// <param name="isDecision">If set to <c>true</c>, it's written at once.</param>
    internal void UpdateAccount(string loginName, Func<FarmAccount, FarmAccount> change, bool isDecision)
    {
        lock (this._lock)
        {
            var current = this._accounts.GetValueOrDefault(loginName);
            var changed = change(current ?? new FarmAccount(loginName));
            if (changed == current)
            {
                return;
            }

            this._accounts[loginName] = changed;
            this._hasDecisions |= isDecision;
            this._hasTracking = true;
        }
    }

    /// <summary>
    /// Writes the file, if something has to be written now.
    /// </summary>
    /// <param name="now">The current time in UTC.</param>
    internal async ValueTask SaveAsync(DateTime now)
    {
        if (this.FilePath is not { } path)
        {
            return;
        }

        using var l = await this._saveLock.LockAsync().ConfigureAwait(false);
        string content;
        lock (this._lock)
        {
            if (!this._hasDecisions && (!this._hasTracking || now - this._savedAt < TrackingSaveInterval))
            {
                return;
            }

            content = JsonSerializer.Serialize(new Content(
                [.. this._characters.Values.OrderBy(character => character.CharacterName, StringComparer.Ordinal)],
                [.. this._accounts.Values.OrderBy(account => account.LoginName, StringComparer.Ordinal)]));
            this._hasDecisions = false;
            this._hasTracking = false;
            this._savedAt = now;
        }

        try
        {
            // Written to a temporary file first, so that a crash while writing doesn't destroy the last saved state.
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path + ".tmp", content).ConfigureAwait(false);
            File.Move(path + ".tmp", path, true);
        }
        catch (Exception ex)
        {
            this._logger.LogError(ex, "Couldn't save the hunting grounds to {Path}.", path);
            lock (this._lock)
            {
                // It's tried again in a minute.
                this._hasTracking = true;
            }
        }
    }

    private void Load(DateTime now)
    {
        if (this.FilePath is not { } path || !File.Exists(path))
        {
            return;
        }

        try
        {
            if (JsonSerializer.Deserialize<Content>(File.ReadAllText(path)) is not { } content)
            {
                return;
            }

            foreach (var character in content.Characters ?? [])
            {
                if (character.Places.Count > 0 || character.IsAutomatic || now - character.HuntedAtUtc < UnusedTime)
                {
                    this._characters[character.CharacterId] = character;
                }
            }

            foreach (var account in content.Accounts ?? [])
            {
                this._accounts[account.LoginName] = account;
            }
        }
        catch (Exception ex)
        {
            // The places are lost otherwise with the next save, so the damaged file is kept.
            this._logger.LogError(ex, "Couldn't load the hunting grounds from {Path}. The file is kept as a copy.", path);
            this.KeepDamagedFile(path);
        }
    }

    private void KeepDamagedFile(string path)
    {
        try
        {
            File.Copy(path, path + ".damaged", true);
        }
        catch (Exception ex)
        {
            this._logger.LogError(ex, "Couldn't copy the damaged file {Path}.", path);
        }
    }

    private sealed record Content(IReadOnlyList<FarmCharacter>? Characters, IReadOnlyList<FarmAccount>? Accounts);
}
