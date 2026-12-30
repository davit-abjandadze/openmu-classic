// <copyright file="PartyInviteChatCommandArgs.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands.Arguments;

/// <summary>
/// Arguments used by <see cref="PartyInviteChatCommandPlugIn"/>.
/// </summary>
public class PartyInviteChatCommandArgs : ArgumentsBase
{
    /// <summary>
    /// Gets or sets the character name of the player who should join the party.
    /// </summary>
    [Argument("char")]
    [ValueReference(ChatCommandValueReference.CharacterName)]
    public string? CharacterName { get; set; }
}
