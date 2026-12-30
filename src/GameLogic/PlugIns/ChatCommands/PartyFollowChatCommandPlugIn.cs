// <copyright file="PartyFollowChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlayerActions.Party;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands.Arguments;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A chat command plugin which warps the player to the map of a member of its party: <c>/follow charname</c>.
/// </summary>
/// <remarks>
/// The game client sends it when a player follows a member who is on another map, and walks to the member then.
/// </remarks>
[Guid("ACEE5B83-3BF6-4243-90B5-4710432880EF")]
[PlugIn]
[Display(Name = nameof(PlugInResources.PartyFollowChatCommandPlugIn_Name), Description = nameof(PlugInResources.PartyFollowChatCommandPlugIn_Description), ResourceType = typeof(PlugInResources))]
[ChatCommandHelp(Command, typeof(PartyFollowChatCommandArgs), CharacterStatus.Normal)]
public class PartyFollowChatCommandPlugIn : ChatCommandPlugInBase<PartyFollowChatCommandArgs>
{
    private const string Command = "/follow";

    private readonly FollowPartyMemberAction _action = new();

    /// <inheritdoc />
    public override string Key => Command;

    /// <inheritdoc/>
    public override CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    protected override async ValueTask DoHandleCommandAsync(Player player, PartyFollowChatCommandArgs arguments)
    {
        await this._action.FollowAsync(player, arguments.CharacterName).ConfigureAwait(false);
    }
}
