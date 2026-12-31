// <copyright file="CharactersAfterRestart.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.CharacterNotifications;

using System.Collections.Concurrent;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.Views.MuHelper;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Finds out what became of the characters which were in the game when the server was restarted,
/// and lets those hunt on whose MU Helper was running.
/// </summary>
/// <remarks>
/// The characters in the game are saved to a file every few seconds instead of only at the shutdown, so that it
/// also works after a crash. At the shutdown the periodic tasks stop before the players are disconnected, so the
/// file keeps the state before it. After the start, the characters of the file are awaited in the game.
/// The MU Helper has to be started by the server, because the client forgets it: at the shutdown the server stops
/// the helper of each player before it closes the connection.
/// </remarks>
internal sealed class CharactersAfterRestart
{
    /// <summary>
    /// A character has to be in the game for this time. An offline session, for example, may enter the game and end at once.
    /// </summary>
    internal static readonly TimeSpan ConfirmationTime = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The time in the game after which the automatic hunting should have gone on.
    /// </summary>
    internal static readonly TimeSpan HuntingTimeout = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The time in the game after which the MU Helper is started, so that the client got everything about its character before.
    /// </summary>
    internal static readonly TimeSpan HuntOnDelay = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The maximum distance to the place where the MU Helper was started. A character which is further away isn't put back there.
    /// </summary>
    private const int MaximumOriginDistance = 20;

    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(5);

    private readonly ConditionalWeakTable<GameContext, ContextState> _states = new();

    /// <summary>
    /// Loads the saved characters at the first call for a game context, publishes what became of them, and saves the current ones.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="configuration">The configuration.</param>
    /// <param name="now">The current time in UTC.</param>
    public async ValueTask ExecuteAsync(GameContext gameContext, CharacterNotificationsConfiguration configuration, DateTime now)
    {
        if (gameContext is not IGameServerContext context || string.IsNullOrWhiteSpace(configuration.DirectoryPath))
        {
            return;
        }

        var state = this._states.GetValue(gameContext, _ => new ContextState());

        // It's called every second, so a slow run must not overlap with the next one.
        if (Interlocked.CompareExchange(ref state.IsRunning, 1, 0) != 0)
        {
            return;
        }

        try
        {
            var path = Path.GetFullPath(Path.Combine(configuration.DirectoryPath, $"characters-in-game-{context.Id}.json"));
            if (state.StartedAt is not { } startedAt)
            {
                state.StartedAt = startedAt = now;
                if (File.Exists(path))
                {
                    state.SavedCharacters = await File.ReadAllTextAsync(path).ConfigureAwait(false);
                    foreach (var saved in JsonSerializer.Deserialize<SavedCharacter[]>(state.SavedCharacters) ?? [])
                    {
                        state.Awaited[saved.LoginName] = new AwaitedCharacter(saved);
                    }
                }
            }

            if (!state.Awaited.IsEmpty)
            {
                await this.CheckAwaitedCharactersAsync(context, state, now, now - startedAt >= TimeSpan.FromMinutes(configuration.ReturnMinutes)).ConfigureAwait(false);
            }

            if (now - state.SavedAt >= SaveInterval)
            {
                state.SavedAt = now;
                await SaveAsync(gameContext, path, state).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            gameContext.LoggerFactory.CreateLogger<CharactersAfterRestart>().LogError(ex, "Unexpected error when checking the characters after a restart.");
        }
        finally
        {
            Interlocked.Exchange(ref state.IsRunning, 0);
        }
    }

    /// <summary>
    /// Puts a character which comes back after a restart to the place where its MU Helper was started. It was saved where
    /// it stood at the restart, which may be at the edge of its hunting ground, and the client hunts around the place of the start.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="character">The character which is about to enter the world.</param>
    public void PlaceAtHuntingGround(Player player, Character character)
    {
        if (player.Account?.LoginName is not { Length: > 0 } loginName)
        {
            return;
        }

        foreach (var (_, state) in this._states)
        {
            if (state.Awaited.TryGetValue(loginName, out var awaited)
                && awaited is { InGameSince: null, Character: { HuntsWithHelper: true, OriginX: { } x, OriginY: { } y } saved }
                && string.Equals(saved.CharacterName, character.Name, StringComparison.Ordinal)
                && saved.MapNumber == character.CurrentMap?.Number
                && new Point(x, y).EuclideanDistanceTo(new Point(character.PositionX, character.PositionY)) <= MaximumOriginDistance)
            {
                character.PositionX = x;
                character.PositionY = y;
                return;
            }
        }
    }

    /// <summary>
    /// Gets a value indicating whether the character hunts automatically: with the MU Helper, or without its player.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns><c>true</c>, if it hunts automatically.</returns>
    internal static bool IsHunting(Player player)
        => player is OfflinePlayer
            ? player is not OfflineStorePlayer
            : player.Attributes?[Stats.IsMuHelperActive] > 0;

    private static async ValueTask SaveAsync(GameContext gameContext, string path, ContextState state)
    {
        var characters = new Dictionary<string, SavedCharacter>(StringComparer.OrdinalIgnoreCase);
        foreach (var player in await gameContext.GetPlayersAsync().ConfigureAwait(false))
        {
            if (player is not OfflinePlayer { RespawnAndContinue: true }
                && !player.PlayerState.CurrentState.IsDisconnectedOrFinished()
                && CreateSavedCharacter(player) is { } character)
            {
                characters[character.LoginName] = character;
            }
        }

        // The server may be restarted again before it's clear what became of all characters, or before they hunt on.
        foreach (var awaited in state.Awaited.Values)
        {
            if (!characters.TryGetValue(awaited.Character.LoginName, out var current)
                || (awaited is { IsHelperHandled: false, Character.HuntsWithHelper: true } && current.CharacterName == awaited.Character.CharacterName))
            {
                characters[awaited.Character.LoginName] = awaited.Character;
            }
        }

        // If the shutdown began in the meantime, some characters may be missing here already.
        var content = JsonSerializer.Serialize(characters.Values.OrderBy(character => character.CharacterName, StringComparer.Ordinal));
        if (content == state.SavedCharacters || gameContext.ArePeriodicTasksStopped)
        {
            return;
        }

        // Written to a temporary file first, so that a crash while writing doesn't destroy the last saved state.
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path + ".tmp", content).ConfigureAwait(false);
        File.Move(path + ".tmp", path, true);
        state.SavedCharacters = content;
    }

    private static SavedCharacter? CreateSavedCharacter(Player player)
    {
        if (player is not { SelectedCharacter.Name: { Length: > 0 } name, Account.LoginName: { Length: > 0 } loginName })
        {
            return null;
        }

        var character = new SavedCharacter(loginName, name, IsHunting(player), player is OfflinePlayer);
        if (!character.HuntsWithHelper || player.MuHelper.StartedAtUtc is not { } startedAt)
        {
            return character;
        }

        character = character with { HelperStartedAtUtc = startedAt, MapNumber = player.CurrentMap?.Definition.Number };

        // Otherwise it hunts wherever it gets, so the place of the start doesn't matter. A dead one starts in the town.
        return player is { IsAlive: true, MuHelperSettings.ReturnToOriginalPosition: true }
            ? character with { OriginX = player.MuHelper.Origin.X, OriginY = player.MuHelper.Origin.Y }
            : character;
    }

    /// <summary>
    /// Determines whether the MU Helper of a character which came back has to be started now.
    /// </summary>
    /// <remarks>
    /// It's decided only once, so that it neither starts again when the player stops it, nor at another place when the player leaves the town.
    /// </remarks>
    private static bool ShouldHuntOn(AwaitedCharacter awaited, Player player, DateTime now)
    {
        if (awaited.IsHelperHandled || !awaited.Character.HuntsWithHelper)
        {
            return false;
        }

        if (IsHunting(player))
        {
            // The player was faster, or continues without the client.
            awaited.IsHelperHandled = true;
            return false;
        }

        if (player.PlayerState.CurrentState == PlayerState.Dead)
        {
            // It was killed while it came back. On some maps, e.g. in the arena, it respawns on the same map outside of a safe zone.
            awaited.IsHelperHandled = true;
            return false;
        }

        if (now - awaited.InGameSince < HuntOnDelay
            || player.PlayerState.CurrentState != PlayerState.EnteredWorld
            || player.CurrentMap is not { } map)
        {
            return false;
        }

        // A character which died or was in an event is in the town now.
        awaited.IsHelperHandled = true;
        return player is { IsAlive: true, CurrentMiniGame: null }
            && (awaited.Character.MapNumber is not { } mapNumber || mapNumber == map.Definition.Number)
            && !player.IsAtSafezone();
    }

    /// <summary>
    /// Starts the MU Helper of a character which came back. It goes on where it was, so the start isn't paid again.
    /// </summary>
    private static async Task HuntOnAsync(Player player, SavedCharacter character)
    {
        try
        {
            // After a crash, the client starts it by itself before its character is in the world. Then it hunts around a wrong place.
            await player.InvokeViewPlugInAsync<IMuHelperStatusUpdatePlugIn>(p => p.StopAsync()).ConfigureAwait(false);

            var elapsed = DateTime.UtcNow - (character.HelperStartedAtUtc ?? DateTime.UtcNow);
            var isStarted = await player.MuHelper.ResumeAsync(elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed).ConfigureAwait(false);
            player.Logger.LogInformation("The MU Helper of {Character} goes on after the restart: {IsStarted}.", character.CharacterName, isStarted);
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Couldn't start the MU Helper of {Character} after the restart.", character.CharacterName);
        }
    }

    /// <summary>
    /// Determines what became of an awaited character.
    /// </summary>
    /// <returns>The outcome; or <c>null</c>, if it isn't clear yet.</returns>
    private static RestartOutcome? GetOutcome(AwaitedCharacter awaited, Player? player, DateTime now, bool isTimeOver)
    {
        if (player is null)
        {
            awaited.InGameSince = null;
            awaited.HuntingSince = null;
            return isTimeOver ? RestartOutcome.NotReturned : null;
        }

        awaited.InGameSince ??= now;
        if (!awaited.Character.IsHunting)
        {
            return now - awaited.InGameSince >= ConfirmationTime ? RestartOutcome.Returned : null;
        }

        if (IsHunting(player))
        {
            awaited.HuntingSince ??= now;
            return now - awaited.HuntingSince >= ConfirmationTime ? RestartOutcome.HuntingGoesOn : null;
        }

        awaited.HuntingSince = null;
        return now - awaited.InGameSince >= HuntingTimeout ? RestartOutcome.ReturnedWithoutHunting : null;
    }

    private async ValueTask CheckAwaitedCharactersAsync(IGameServerContext context, ContextState state, DateTime now, bool isTimeOver)
    {
        // A player may come back on another game server, or with another character. The latter needs no message.
        var playersByLogin = new Dictionary<string, Player>(StringComparer.OrdinalIgnoreCase);
        foreach (var (gameContext, _) in this._states)
        {
            foreach (var player in await gameContext.GetPlayersAsync().ConfigureAwait(false))
            {
                if (player is { SelectedCharacter: not null, Account.LoginName: { Length: > 0 } loginName } && !player.PlayerState.CurrentState.IsDisconnectedOrFinished())
                {
                    playersByLogin[loginName] = player;
                }
            }
        }

        foreach (var awaited in state.Awaited.Values)
        {
            var player = playersByLogin.GetValueOrDefault(awaited.Character.LoginName);
            if (player is not null && !string.Equals(player.SelectedCharacter?.Name, awaited.Character.CharacterName, StringComparison.Ordinal))
            {
                state.Awaited.TryRemove(awaited.Character.LoginName, out _);
                continue;
            }

            if (GetOutcome(awaited, player, now, isTimeOver) is { } outcome)
            {
                state.Awaited.TryRemove(awaited.Character.LoginName, out _);
                await context.EventPublisher.GameEventAsync(new CharacterAfterRestartEvent(context.Id, now, awaited.Character.CharacterName, outcome)).ConfigureAwait(false);
            }
            else if (player is not null && ShouldHuntOn(awaited, player, now))
            {
                // Not awaited, so that a client which doesn't receive anything doesn't hold up the others.
                _ = HuntOnAsync(player, awaited.Character);
            }
        }
    }

    /// <summary>
    /// A character which was in the game.
    /// </summary>
    /// <param name="LoginName">The login name of its account.</param>
    /// <param name="CharacterName">The name of the character.</param>
    /// <param name="IsHunting">If set to <c>true</c>, it was hunting automatically.</param>
    /// <param name="IsOffline">If set to <c>true</c>, it was in the game without its player. Such a session goes on by itself, see <see cref="OfflineSessionPersistence"/>.</param>
    /// <param name="HelperStartedAtUtc">The time when the MU Helper was started, or <c>null</c>, if it's not known.</param>
    /// <param name="MapNumber">The number of the map of the hunting ground, or <c>null</c>, if it's not known.</param>
    /// <param name="OriginX">The x-coordinate of the place to which the MU Helper returns, or <c>null</c>, if it doesn't.</param>
    /// <param name="OriginY">The y-coordinate of this place.</param>
    internal sealed record SavedCharacter(string LoginName, string CharacterName, bool IsHunting, bool IsOffline = false, DateTime? HelperStartedAtUtc = null, short? MapNumber = null, byte? OriginX = null, byte? OriginY = null)
    {
        /// <summary>
        /// Gets a value indicating whether it was hunting with the MU Helper of its client.
        /// </summary>
        [JsonIgnore]
        public bool HuntsWithHelper => this.IsHunting && !this.IsOffline;
    }

    private sealed class AwaitedCharacter(SavedCharacter character)
    {
        public SavedCharacter Character { get; } = character;

        public DateTime? InGameSince { get; set; }

        public DateTime? HuntingSince { get; set; }

        public bool IsHelperHandled { get; set; }
    }

    private sealed class ContextState
    {
#pragma warning disable SA1401 // Fields should be private: used with Interlocked, which needs a field.
        public int IsRunning;
#pragma warning restore SA1401

        public DateTime? StartedAt { get; set; }

        public DateTime SavedAt { get; set; }

        public string SavedCharacters { get; set; } = "[]";

        /// <summary>
        /// Gets the awaited characters by the login name of their account. Characters enter the world while they're checked.
        /// </summary>
        public ConcurrentDictionary<string, AwaitedCharacter> Awaited { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
