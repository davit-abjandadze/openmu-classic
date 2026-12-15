// <copyright file="PartyLeaderChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlayerActions.Party;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands.Arguments;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A chat command plugin which lets the party master hand the role over to another member: <c>/partyleader charname</c>.
/// </summary>
/// <remarks>
/// The original game has no way to change the party master without dissolving the party,
/// so this is a server-side command only.
/// </remarks>
[Guid("2F6B0E39-5C8A-4E7D-9B14-7A3C1D58E2F6")]
[PlugIn]
[Display(Name = nameof(PlugInResources.PartyLeaderChatCommandPlugIn_Name), Description = nameof(PlugInResources.PartyLeaderChatCommandPlugIn_Description), ResourceType = typeof(PlugInResources))]
[ChatCommandHelp(Command, typeof(PartyLeaderChatCommandArgs), CharacterStatus.Normal)]
public class PartyLeaderChatCommandPlugIn : ChatCommandPlugInBase<PartyLeaderChatCommandArgs>
{
    private const string Command = "/partyleader";

    private readonly PartyChangeMasterAction _action = new();

    /// <inheritdoc />
    public override string Key => Command;

    /// <inheritdoc/>
    /// <remarks>Every player may lead a party, so every player may hand the role over.</remarks>
    public override CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    protected override async ValueTask DoHandleCommandAsync(Player player, PartyLeaderChatCommandArgs arguments)
    {
        await this._action.ChangeMasterAsync(player, arguments.CharacterName).ConfigureAwait(false);
    }
}
