// <copyright file="BossRespawnStore.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.NPC;

using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using MUnique.OpenMU.Persistence;
using Nito.AsyncEx;

/// <summary>
/// Keeps the respawn times of the killed bosses of one game server in a file, so that they stay dead over a
/// restart and respawn when they would have without it. If the time passed in the meantime, they spawn as usual.
/// </summary>
/// <remarks>
/// The file is written with every kill instead of only at the shutdown, so that it survives a crash, too.
/// Deleting the file while the server is stopped lets all bosses spawn at the next start.
/// </remarks>
internal sealed class BossRespawnStore
{
    /// <summary>
    /// The minimum respawn delay of the monsters which are saved. The common monsters respawn within
    /// seconds or a few minutes, so it's not worth to write a file for each of their kills.
    /// </summary>
    internal static readonly TimeSpan MinimumRespawnDelay = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<(Guid SpawnAreaId, int SpawnIndex), SavedRespawn> _respawns = new();
    private readonly AsyncLock _saveLock = new();
    private readonly string _path;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="BossRespawnStore"/> class and loads the saved respawn times.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="logger">The logger.</param>
    internal BossRespawnStore(string path, ILogger logger)
    {
        this._path = Path.GetFullPath(path);
        this._logger = logger;
        this.Load();
    }

    /// <summary>
    /// Gets the remaining time until the killed monster of a spawn area respawns.
    /// </summary>
    /// <param name="spawnArea">The spawn area.</param>
    /// <param name="spawnIndex">The index of the monster within the spawn area.</param>
    /// <returns>The remaining time, or <see langword="null"/> if the monster doesn't wait for its respawn.</returns>
    internal TimeSpan? GetRemainingTime(MonsterSpawnArea spawnArea, int spawnIndex)
    {
        if (spawnArea.MonsterDefinition is not { } definition
            || !this._respawns.TryGetValue((spawnArea.GetId(), spawnIndex), out var respawn)
            || respawn.MonsterNumber != definition.Number)
        {
            return null;
        }

        var remaining = respawn.RespawnAtUtc - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            return null;
        }

        // It never waits longer than after a new kill, e.g. when the delay got reduced or the clock was changed.
        return remaining < definition.RespawnDelay ? remaining : definition.RespawnDelay;
    }

    /// <summary>
    /// Saves the respawn time of a monster which just got killed, if it's one with a long respawn delay.
    /// </summary>
    /// <param name="killed">The killed monster.</param>
    internal async ValueTask SaveAsync(NonPlayerCharacter killed)
    {
        var id = killed.SpawnArea.GetId();
        if (killed.SpawnArea.SpawnTrigger != SpawnTrigger.Automatic
            || killed.Definition.RespawnDelay < MinimumRespawnDelay
            || id == Guid.Empty)
        {
            return;
        }

        var respawnAt = DateTime.UtcNow + killed.Definition.RespawnDelay;
        this._respawns[(id, killed.SpawnIndex)] = new SavedRespawn(id, killed.SpawnIndex, killed.Definition.Number, killed.Definition.Designation.ValueInNeutralLanguage, respawnAt);

        try
        {
            using var l = await this._saveLock.LockAsync().ConfigureAwait(false);
            await this.WriteAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            this._logger.LogError(ex, "Couldn't save the respawn time of {Monster} to {Path}.", killed, this._path);
        }
    }

    private async ValueTask WriteAsync()
    {
        var now = DateTime.UtcNow;
        foreach (var (key, respawn) in this._respawns)
        {
            if (respawn.RespawnAtUtc <= now)
            {
                this._respawns.TryRemove(KeyValuePair.Create(key, respawn));
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(this._path)!);

        // Written to a temporary file first, so that a crash while writing doesn't destroy the last saved state.
        var temporaryPath = this._path + ".tmp";
        await using (var stream = File.Create(temporaryPath))
        {
            await JsonSerializer.SerializeAsync(stream, this._respawns.Values.OrderBy(r => r.RespawnAtUtc)).ConfigureAwait(false);
            stream.Flush(true);
        }

        File.Move(temporaryPath, this._path, true);
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(this._path))
            {
                return;
            }

            foreach (var respawn in JsonSerializer.Deserialize<SavedRespawn[]>(File.ReadAllText(this._path)) ?? [])
            {
                this._respawns[(respawn.SpawnAreaId, respawn.SpawnIndex)] = respawn;
            }

            var waiting = this._respawns.Values.Count(r => r.RespawnAtUtc > DateTime.UtcNow);
            this._logger.LogInformation("Loaded {Count} killed bosses which still wait for their respawn from {Path}.", waiting, this._path);
        }
        catch (Exception ex)
        {
            this._logger.LogError(ex, "Couldn't load the respawn times of the bosses from {Path}, so they spawn as usual.", this._path);
        }
    }

    /// <summary>
    /// The saved respawn of a killed monster.
    /// </summary>
    /// <param name="SpawnAreaId">The id of the spawn area.</param>
    /// <param name="SpawnIndex">The index of the monster within the spawn area.</param>
    /// <param name="MonsterNumber">The number of the monster, so that another monster in the same spawn area isn't affected.</param>
    /// <param name="Name">The name of the monster, only for people who read the file.</param>
    /// <param name="RespawnAtUtc">The time of the respawn.</param>
    internal sealed record SavedRespawn(Guid SpawnAreaId, int SpawnIndex, short MonsterNumber, string? Name, DateTime RespawnAtUtc);
}
