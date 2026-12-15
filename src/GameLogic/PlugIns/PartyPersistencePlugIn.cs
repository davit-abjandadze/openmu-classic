// <copyright file="PartyPersistencePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Keeps the parties of a game server over a restart: it saves the members of every party periodically
/// to a file, and restores the parties from it when the game server starts. The members are restored as
/// offline members, and the <see cref="PartyAutoRejoinPlugIn"/> puts each of them back into the party
/// when the character enters the world again.
/// </summary>
/// <remarks>
/// The parties are saved periodically instead of only at the shutdown, so that they survive a crash, too.
/// A party which changed after the last save, e.g. a member who left in the last seconds before a crash,
/// is restored as it was saved.
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.PartyPersistencePlugIn_Name), Description = nameof(PlugInResources.PartyPersistencePlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("8C1E4F2A-6B3D-4A97-9E05-D27F31B8C64E")]
public sealed class PartyPersistencePlugIn : IPeriodicTaskPlugIn, ISupportCustomConfiguration<PartyPersistencePlugInConfiguration>, ISupportDefaultCustomConfiguration
{
    /// <summary>
    /// Identifies the running server process, so that a game context doesn't restore the parties which
    /// another game context of the same process saved, e.g. the many game contexts of the tests.
    /// So the parties are only restored after a restart of the whole server process, not when a game
    /// server is stopped and started again in the admin panel.
    /// </summary>
    private static readonly string CurrentProcessToken = CreateProcessToken();

    private readonly ConditionalWeakTable<GameContext, ContextState> _states = new();

    /// <inheritdoc />
    public PartyPersistencePlugInConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    public async ValueTask ExecuteTaskAsync(GameContext gameContext)
    {
        var state = this._states.GetValue(gameContext, _ => new ContextState());
        if (DateTime.UtcNow < state.NextRunUtc

            // The task is started every second, so a slow file system must not let two runs overlap.
            || Interlocked.CompareExchange(ref state.IsRunning, 1, 0) != 0)
        {
            return;
        }

        var logger = gameContext.LoggerFactory.CreateLogger<PartyPersistencePlugIn>();
        try
        {
            var configuration = this.Configuration ??= new PartyPersistencePlugInConfiguration();
            var path = GetFilePath(gameContext, configuration);
            state.NextRunUtc = DateTime.UtcNow + (configuration.Interval > TimeSpan.Zero ? configuration.Interval : TimeSpan.FromSeconds(10));
            if (!state.IsRestored)
            {
                state.IsRestored = true;
                await TryRestoreAsync(gameContext, path, configuration, logger).ConfigureAwait(false);
            }

            await SaveAsync(gameContext, path).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error when saving the parties.");
        }
        finally
        {
            Interlocked.Exchange(ref state.IsRunning, 0);
        }
    }

    /// <inheritdoc />
    public void ForceStart()
    {
        // The parties are saved often enough. A forced run could only happen before the restore, which runs with the first execution anyway.
    }

    /// <inheritdoc />
    public object CreateDefaultConfig() => new PartyPersistencePlugInConfiguration();

    /// <summary>
    /// Saves the parties of the game context to the file.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="path">The path of the file.</param>
    internal static async ValueTask SaveAsync(IGameContext gameContext, string path)
    {
        var parties = gameContext.PartyManager.GetParties()
            .Select(party => party.PartyList.Select(member => new SavedMember(GetCharacterId(member), member.Name)).ToArray())
            .Where(members => members.Length > 1)
            .ToArray();
        var data = new SavedParties(DateTime.UtcNow, parties, CurrentProcessToken);

        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        // Written to a temporary file first, so that a crash while writing doesn't destroy the last saved state.
        await File.WriteAllTextAsync(fullPath + ".tmp", JsonSerializer.Serialize(data)).ConfigureAwait(false);
        File.Move(fullPath + ".tmp", fullPath, true);
    }

    /// <summary>
    /// Restores the parties of the file into the game context.
    /// A member who is already online without a party is added as the player itself,
    /// the others as <see cref="OfflinePartyMember"/>, which are replaced when they enter the world again.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="path">The path of the file.</param>
    /// <param name="maximumDowntime">The maximum age of the saved parties.</param>
    /// <param name="includeOwnProcess">If set to <c>true</c>, the parties are restored even if they were saved by the current process.</param>
    /// <returns>The number of the restored parties.</returns>
    internal static async ValueTask<int> RestoreAsync(IGameContext gameContext, string path, TimeSpan maximumDowntime, bool includeOwnProcess = false)
    {
        if (!File.Exists(path))
        {
            return 0;
        }

        SavedParties? data;
        await using (var stream = File.OpenRead(path))
        {
            data = await JsonSerializer.DeserializeAsync<SavedParties>(stream).ConfigureAwait(false);
        }

        if (data?.Parties is not { } savedParties
            || DateTime.UtcNow - data.SavedAtUtc > maximumDowntime
            || (!includeOwnProcess && data.ProcessToken == CurrentProcessToken))
        {
            return 0;
        }

        var restoredCount = 0;
        var restoredNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var savedMembers in savedParties)
        {
            var members = new List<IPartyMember>(savedMembers.Length);
            foreach (var savedMember in savedMembers)
            {
                if (string.IsNullOrEmpty(savedMember.Name) || !restoredNames.Add(savedMember.Name))
                {
                    continue;
                }

                if (gameContext.GetPlayerByCharacterName(savedMember.Name) is { } player)
                {
                    // The player entered the world before the restore, so the auto rejoin found nothing.
                    // If it joined another party in the meantime, it stays there.
                    if (player.Party is null)
                    {
                        members.Add(player);
                    }
                }
                else
                {
                    members.Add(new OfflinePartyMember(savedMember.CharacterId, savedMember.Name));
                }
            }

            if (members.Count < 2)
            {
                continue;
            }

            // The first member is the party master, because it's saved as the first entry of the party list.
            var party = gameContext.PartyManager.CreateParty();
            foreach (var member in members)
            {
                await party.AddAsync(member).ConfigureAwait(false);
            }

            restoredCount++;
        }

        return restoredCount;
    }

    private static async ValueTask TryRestoreAsync(GameContext gameContext, string path, PartyPersistencePlugInConfiguration configuration, ILogger logger)
    {
        if (!gameContext.PlugInManager.IsPlugInActive(typeof(PartyAutoRejoinPlugIn)))
        {
            // Without it, nobody would return into the restored parties.
            logger.LogWarning("The parties are not restored, because the {PlugIn} is not active.", nameof(PartyAutoRejoinPlugIn));
            return;
        }

        try
        {
            var count = await RestoreAsync(gameContext, path, configuration.MaximumDowntime).ConfigureAwait(false);
            logger.LogInformation("Restored {Count} parties from {Path}.", count, path);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Couldn't restore the parties from {Path}.", path);
        }
    }

    private static string GetFilePath(IGameContext gameContext, PartyPersistencePlugInConfiguration configuration)
    {
        var directory = string.IsNullOrWhiteSpace(configuration.DirectoryPath) ? "Parties" : configuration.DirectoryPath;
        var serverId = (gameContext as IGameServerContext)?.Id ?? 0;
        return Path.Combine(directory, $"parties-{serverId}.json");
    }

    private static string CreateProcessToken()
    {
        using var process = Process.GetCurrentProcess();
        return $"{Environment.ProcessId}-{process.StartTime.ToUniversalTime().Ticks}";
    }

    private static Guid GetCharacterId(IPartyMember member) => member switch
    {
        Player player => player.SelectedCharacter?.Id ?? Guid.Empty,
        OfflinePartyMember offline => offline.CharacterId,
        _ => Guid.Empty,
    };

    /// <summary>
    /// The saved parties of a game server.
    /// </summary>
    /// <param name="SavedAtUtc">The time of the save.</param>
    /// <param name="Parties">The members of each party, the party master first.</param>
    /// <param name="ProcessToken">Identifies the server process which saved the parties.</param>
    internal sealed record SavedParties(DateTime SavedAtUtc, SavedMember[][] Parties, string? ProcessToken);

    /// <summary>
    /// A saved party member.
    /// </summary>
    /// <param name="CharacterId">The id of the character, to find it after it got renamed.</param>
    /// <param name="Name">The name of the character.</param>
    internal sealed record SavedMember(Guid CharacterId, string Name);

    private sealed class ContextState
    {
#pragma warning disable SA1401 // Fields should be private: used with Interlocked, which needs a field.
        public int IsRunning;
#pragma warning restore SA1401

        public DateTime NextRunUtc { get; set; }

        public bool IsRestored { get; set; }
    }
}
