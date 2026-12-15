// <copyright file="PartyChangeMasterAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Party;

using MUnique.OpenMU.GameLogic;

/// <summary>
/// Action to hand the party master role over to another member of the party.
/// </summary>
public class PartyChangeMasterAction
{
    /// <summary>
    /// Makes the member with the given character name the new party master.
    /// Only the current party master may do this, and the new master has to be connected.
    /// </summary>
    /// <param name="player">The player who requests the change, which has to be the party master.</param>
    /// <param name="characterName">The character name of the member who should become the party master.</param>
    /// <returns><c>True</c>, if the party master was changed; Otherwise, <c>false</c>.</returns>
    public async ValueTask<bool> ChangeMasterAsync(Player player, string? characterName)
    {
        if (player.Party is not { } party)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.YouAreNotInParty)).ConfigureAwait(false);
            return false;
        }

        if (!Equals(party.PartyMaster, player))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.YouAreNotPartyMaster)).ConfigureAwait(false);
            return false;
        }

        if (string.IsNullOrWhiteSpace(characterName))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.CharacterNameIsRequired)).ConfigureAwait(false);
            return false;
        }

        var newMaster = party.PartyList.FirstOrDefault(member => string.Equals(member.Name, characterName, StringComparison.OrdinalIgnoreCase));
        if (newMaster is null)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PlayerIsNotInYourParty), characterName).ConfigureAwait(false);
            return false;
        }

        if (Equals(newMaster, player))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.YouAreAlreadyPartyMaster)).ConfigureAwait(false);
            return false;
        }

        if (!newMaster.IsConnected)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PartyMemberIsOffline), newMaster.Name).ConfigureAwait(false);
            return false;
        }

        if (!await party.ChangeMasterAsync(newMaster).ConfigureAwait(false))
        {
            // The member left or disconnected in the meantime.
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PartyMemberIsOffline), newMaster.Name).ConfigureAwait(false);
            return false;
        }

        foreach (var member in party.PartyList.OfType<Player>())
        {
            await member.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.NewPartyMaster), newMaster.Name).ConfigureAwait(false);
        }

        return true;
    }
}
