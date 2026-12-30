// <copyright file="PartyInviteChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlayerActions.Party;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands.Arguments;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A chat command plugin which invites a player to the own party, wherever he is: <c>/party charname</c>.
/// </summary>
/// <remarks>
/// The rules are the ones of the request to a player nearby, see <see cref="PartyRequestAction"/>.
/// </remarks>
[Guid("CD73E3FC-E675-44B2-A87E-4AF8D8D73E33")]
[PlugIn]
[Display(Name = nameof(PlugInResources.PartyInviteChatCommandPlugIn_Name), Description = nameof(PlugInResources.PartyInviteChatCommandPlugIn_Description), ResourceType = typeof(PlugInResources))]
[ChatCommandHelp(Command, typeof(PartyInviteChatCommandArgs), CharacterStatus.Normal)]
public class PartyInviteChatCommandPlugIn : ChatCommandPlugInBase<PartyInviteChatCommandArgs>
{
    private const string Command = "/party";

    private readonly PartyInviteByNameAction _action = new();

    /// <inheritdoc />
    public override string Key => Command;

    /// <inheritdoc/>
    public override CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    protected override async ValueTask DoHandleCommandAsync(Player player, PartyInviteChatCommandArgs arguments)
    {
        await this._action.InviteAsync(player, arguments.CharacterName).ConfigureAwait(false);
    }
}
