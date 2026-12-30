// <copyright file="PartyInviteByNameAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Party;

using System.Runtime.CompilerServices;

/// <summary>
/// Invites a player to the own party by the character name, wherever this player is.
/// </summary>
public class PartyInviteByNameAction
{
    /// <summary>
    /// The time a player has to wait before he can invite the same player again. The question blocks e.g. the potions
    /// of the asked player until it's answered, so without a limit it would be a weapon from any distance.
    /// </summary>
    internal static readonly TimeSpan SamePlayerInterval = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The time a player has to wait before he can invite the next player.
    /// </summary>
    internal static readonly TimeSpan NextPlayerInterval = TimeSpan.FromSeconds(2);

    private readonly PartyRequestAction _requestAction = new();

    private readonly ConditionalWeakTable<Player, Dictionary<string, DateTimeOffset>> _invitations = new();

    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="PartyInviteByNameAction"/> class.
    /// </summary>
    /// <param name="timeProvider">The time provider.</param>
    public PartyInviteByNameAction(TimeProvider? timeProvider = null)
    {
        this._timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Invites the player with the given character name. The rules are the ones of the request to a player nearby.
    /// </summary>
    /// <param name="player">The inviting player.</param>
    /// <param name="characterName">The character name of the player who should join.</param>
    public async ValueTask InviteAsync(Player player, string? characterName)
    {
        if (string.IsNullOrWhiteSpace(characterName))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.CharacterNameIsRequired)).ConfigureAwait(false);
            return;
        }

        if (player.GameContext.GetPlayerByCharacterName(characterName) is not { SelectedCharacter: not null } invited)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.CharacterNotFound), characterName).ConfigureAwait(false);
            return;
        }

        if (Equals(invited, player))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.CantInviteYourself)).ConfigureAwait(false);
            return;
        }

        if (!this.TryRegisterInvitation(player, invited.Name))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PartyInvitationTooEarly), invited.Name).ConfigureAwait(false);
            return;
        }

        await this._requestAction.HandlePartyRequestAsync(player, invited).ConfigureAwait(false);
    }

    private bool TryRegisterInvitation(Player player, string invitedName)
    {
        var now = this._timeProvider.GetUtcNow();
        var invitations = this._invitations.GetOrCreateValue(player);
        lock (invitations)
        {
            foreach (var expired in invitations.Where(i => now - i.Value >= SamePlayerInterval).Select(i => i.Key).ToList())
            {
                invitations.Remove(expired);
            }

            if (invitations.ContainsKey(invitedName) || invitations.Values.Any(time => now - time < NextPlayerInterval))
            {
                return false;
            }

            invitations[invitedName] = now;
            return true;
        }
    }
}
