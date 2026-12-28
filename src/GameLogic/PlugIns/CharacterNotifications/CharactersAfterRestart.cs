// <copyright file="CharactersAfterRestart.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.CharacterNotifications;

using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Finds out what became of the characters which were in the game when the server was restarted.
/// </summary>
/// <remarks>
/// The characters in the game are saved to a file every few seconds instead of only at the shutdown, so that it
/// also works after a crash. At the shutdown the periodic tasks stop before the players are disconnected, so the
/// file keeps the state before it. After the start, the characters of the file are awaited in the game.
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
                    state.Awaited.AddRange((JsonSerializer.Deserialize<SavedCharacter[]>(state.SavedCharacters) ?? []).Select(saved => new AwaitedCharacter(saved)));
                }
            }

            if (state.Awaited.Count > 0)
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
    /// Gets a value indicating whether the character hunts automatically: with the MU Helper, or without its player.
    /// </summary>
    private static bool IsHunting(Player player)
        => player is OfflinePlayer
            ? player is not OfflineStorePlayer
            : player.Attributes?[Stats.IsMuHelperActive] > 0;

    private static async ValueTask SaveAsync(GameContext gameContext, string path, ContextState state)
    {
        var characters = (await gameContext.GetPlayersAsync().ConfigureAwait(false))
            .Where(player => player is not OfflinePlayer { RespawnAndContinue: true } && !player.PlayerState.CurrentState.IsDisconnectedOrFinished())
            .Select(player => player is { SelectedCharacter.Name: { Length: > 0 } name, Account.LoginName: { Length: > 0 } loginName }
                ? new SavedCharacter(loginName, name, IsHunting(player))
                : null)
            .OfType<SavedCharacter>()
            .ToList();

        // The server may be restarted again before it's clear what became of all characters.
        var logins = characters.Select(character => character.LoginName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        characters.AddRange(state.Awaited.Select(awaited => awaited.Character).Where(character => !logins.Contains(character.LoginName)));

        // If the shutdown began in the meantime, some characters may be missing here already.
        var content = JsonSerializer.Serialize(characters.OrderBy(character => character.CharacterName, StringComparer.Ordinal));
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

        foreach (var awaited in state.Awaited.ToList())
        {
            var player = playersByLogin.GetValueOrDefault(awaited.Character.LoginName);
            if (player is not null && !string.Equals(player.SelectedCharacter?.Name, awaited.Character.CharacterName, StringComparison.Ordinal))
            {
                state.Awaited.Remove(awaited);
                continue;
            }

            if (GetOutcome(awaited, player, now, isTimeOver) is { } outcome)
            {
                state.Awaited.Remove(awaited);
                await context.EventPublisher.GameEventAsync(new CharacterAfterRestartEvent(context.Id, now, awaited.Character.CharacterName, outcome)).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// A character which was in the game.
    /// </summary>
    /// <param name="LoginName">The login name of its account.</param>
    /// <param name="CharacterName">The name of the character.</param>
    /// <param name="IsHunting">If set to <c>true</c>, it was hunting automatically.</param>
    internal sealed record SavedCharacter(string LoginName, string CharacterName, bool IsHunting);

    private sealed class AwaitedCharacter(SavedCharacter character)
    {
        public SavedCharacter Character { get; } = character;

        public DateTime? InGameSince { get; set; }

        public DateTime? HuntingSince { get; set; }
    }

    private sealed class ContextState
    {
#pragma warning disable SA1401 // Fields should be private: used with Interlocked, which needs a field.
        public int IsRunning;
#pragma warning restore SA1401

        public DateTime? StartedAt { get; set; }

        public DateTime SavedAt { get; set; }

        public string SavedCharacters { get; set; } = "[]";

        public List<AwaitedCharacter> Awaited { get; } = [];
    }
}
