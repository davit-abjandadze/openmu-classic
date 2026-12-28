// <copyright file="OfflineSessionPersistence.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Offline;

using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Lets the offline sessions of one kind go on after a restart of the server.
/// </summary>
/// <remarks>
/// The sessions of each game server are saved to a file with every change instead of only at the shutdown,
/// so that they survive a crash, too.
/// </remarks>
/// <param name="fileName">The name of the file, without the id of the game server.</param>
/// <param name="onlyStore">If set to <c>true</c>, it's about the offline stores, otherwise about the offline leveling.</param>
internal sealed class OfflineSessionPersistence(string fileName, bool onlyStore)
{
    private readonly ConditionalWeakTable<IGameContext, ContextState> _states = new();

    /// <summary>
    /// Restores the sessions at the first call for a game context, and saves them after every change.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="directoryPath">The path of the directory of the file. If it's empty, nothing is saved.</param>
    /// <param name="endSessionsAsync">Ends the sessions which are over, before the others are saved.</param>
    public async ValueTask ExecuteAsync(GameContext gameContext, string? directoryPath, Func<ILogger, ValueTask>? endSessionsAsync = null)
    {
        var state = this._states.GetValue(gameContext, _ => new ContextState());

        // It's called every second, so a slow run must not overlap with the next one.
        if (Interlocked.CompareExchange(ref state.IsRunning, 1, 0) != 0)
        {
            return;
        }

        var logger = gameContext.LoggerFactory.CreateLogger<OfflineSessionPersistence>();
        try
        {
            var path = string.IsNullOrWhiteSpace(directoryPath)
                ? null
                : Path.GetFullPath(Path.Combine(directoryPath, $"{fileName}-{(gameContext as IGameServerContext)?.Id ?? 0}.json"));
            if (!state.IsRestored)
            {
                state.IsRestored = true;
                if (path is not null && File.Exists(path))
                {
                    state.SavedSessions = await File.ReadAllTextAsync(path).ConfigureAwait(false);
                    await this.RestoreAsync(gameContext, state.SavedSessions, logger).ConfigureAwait(false);
                }
            }

            if (endSessionsAsync is not null)
            {
                await endSessionsAsync(logger).ConfigureAwait(false);
            }

            if (path is not null)
            {
                await this.SaveAsync(gameContext, path, state).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error when saving {FileName}.", fileName);
        }
        finally
        {
            Interlocked.Exchange(ref state.IsRunning, 0);
        }
    }

    private static SavedOfflineSession? CreateSavedSession(OfflinePlayer player)
    {
        if (player.AccountLoginName is not { Length: > 0 } loginName || player.SelectedCharacter?.Name is not { Length: > 0 } characterName)
        {
            return null;
        }

        var session = new SavedOfflineSession(loginName, characterName, player.ClientIpAddress, player.StartTimestamp);
        if (player is OfflineStorePlayer store)
        {
            return store.IsStarted ? session : null;
        }

        // Without a map, the character didn't enter the game yet. The session of one which died or got disconnected, e.g. by a game master, is over.
        return player.CurrentMap is { } map && player.IsAlive && !player.PlayerState.CurrentState.IsDisconnectedOrFinished()
            ? session with { MapNumber = map.Definition.Number, OriginX = player.HuntingOrigin.X, OriginY = player.HuntingOrigin.Y }
            : null;
    }

    private async ValueTask RestoreAsync(GameContext gameContext, string savedSessions, ILogger logger)
    {
        foreach (var session in JsonSerializer.Deserialize<SavedOfflineSession[]>(savedSessions) ?? [])
        {
            if (gameContext.ArePeriodicTasksStopped)
            {
                // The server stops already again. The file isn't written anymore, so the next start gets them all.
                return;
            }

            try
            {
                var isRestored = await gameContext.OfflinePlayerManager.RestoreAsync(gameContext, session, onlyStore).ConfigureAwait(false);
                logger.LogInformation("Offline session of {Character} goes on after the restart: {IsRestored}. Only the store: {OnlyStore}", session.CharacterName, isRestored, onlyStore);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Couldn't restore the offline session of {Character} after the restart.", session.CharacterName);
            }
        }
    }

    private async ValueTask SaveAsync(GameContext gameContext, string path, ContextState state)
    {
        var sessions = gameContext.OfflinePlayerManager.OfflinePlayers
            .Where(player => player is OfflineStorePlayer == onlyStore)
            .Select(CreateSavedSession)
            .OfType<SavedOfflineSession>()
            .OrderBy(session => session.StartedAtUtc)
            .ThenBy(session => session.LoginName, StringComparer.Ordinal);
        var content = JsonSerializer.Serialize(sessions);

        // The shutdown stops the periodic tasks before it disconnects the players. If it began in the meantime,
        // some sessions may be missing here, but they should go on after the restart.
        if (content == state.SavedSessions || gameContext.ArePeriodicTasksStopped)
        {
            return;
        }

        // Written to a temporary file first, so that a crash while writing doesn't destroy the last saved state.
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path + ".tmp", content).ConfigureAwait(false);
        File.Move(path + ".tmp", path, true);
        state.SavedSessions = content;
    }

    private sealed class ContextState
    {
#pragma warning disable SA1401 // Fields should be private: used with Interlocked, which needs a field.
        public int IsRunning;
#pragma warning restore SA1401

        public bool IsRestored { get; set; }

        public string SavedSessions { get; set; } = "[]";
    }
}
