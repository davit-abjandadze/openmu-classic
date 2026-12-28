// <copyright file="UnrequestedCharacterListPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;
using MUnique.OpenMU.GameLogic.PlayerActions.Character;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Sends the character list to a client which logged in again without ever asking for it.
/// </summary>
/// <remarks>
/// The automatic reconnect of the client requests the list only on its first attempt. When the list doesn't
/// arrive in time then, e.g. because the server is busy after a restart, the client logs in over and over
/// again and waits for a list which it never requests: the player hangs in "reconnecting" for good.
/// Such a client is recognized by its previous login, which ended without a request. All others request
/// the list right after the login, so they never get it unasked.
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.UnrequestedCharacterListPlugIn_Name), Description = nameof(PlugInResources.UnrequestedCharacterListPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("3E9C5B0A-7D41-4C1E-9A56-0B8F27D1E6C4")]
public class UnrequestedCharacterListPlugIn : IPlayerStateChangedPlugIn
{
    /// <summary>
    /// A hanging client logs in again after a few seconds, so an older login says nothing about the next one.
    /// </summary>
    private static readonly TimeSpan MaximumAge = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The end of the last login by login name, if the client didn't request the character list during it.
    /// </summary>
    private readonly ConcurrentDictionary<string, DateTime> _loginsWithoutRequest = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the time which the client gets to request the list itself.
    /// It has to be shorter than the 10 seconds which the client waits for the list.
    /// </summary>
    internal TimeSpan WaitForRequest { get; set; } = TimeSpan.FromSeconds(2);

    /// <inheritdoc />
    public ValueTask PlayerStateChangedAsync(Player player, State previousState, State currentState)
    {
        if (currentState == PlayerState.CharacterSelection)
        {
            if (player.Account is { } account)
            {
                this._loginsWithoutRequest.TryRemove(account.LoginName, out _);
            }
        }
        else if (previousState == PlayerState.Authenticated && currentState == PlayerState.Disconnected)
        {
            if (player.Account is { } account)
            {
                this._loginsWithoutRequest[account.LoginName] = DateTime.UtcNow;
            }
        }
        else if (previousState == PlayerState.LoginScreen && currentState == PlayerState.Authenticated && !this._loginsWithoutRequest.IsEmpty)
        {
            // The login packet is still being handled and holds the persistence lock of the player.
            // Without suppressing the flow, the task would believe that it holds the lock, too.
            using (ExecutionContext.SuppressFlow())
            {
                _ = Task.Run(() => this.SendListIfNotRequestedAsync(player));
            }
        }
        else
        {
            // The other states have nothing to do with the character list.
        }

        return ValueTask.CompletedTask;
    }

    private async Task SendListIfNotRequestedAsync(Player player)
    {
        try
        {
            await Task.Delay(this.WaitForRequest).ConfigureAwait(false);
            await player.RunPersistenceExclusiveAsync(async () =>
            {
                if (player.PlayerState.CurrentState != PlayerState.Authenticated
                    || player.Account is not { } account
                    || !this._loginsWithoutRequest.TryRemove(account.LoginName, out var lastLoginEnd)
                    || DateTime.UtcNow - lastLoginEnd > MaximumAge)
                {
                    return;
                }

                player.Logger.LogInformation("Sending the character list to account {Account}, because its client logged in again without requesting it.", account.LoginName);
                await new RequestCharacterListAction().RequestCharacterListAsync(player).ConfigureAwait(false);
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Couldn't send the character list, which the client didn't request.");
        }
    }
}
