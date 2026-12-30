// <copyright file="PartyFollowChatCommandArgs.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands.Arguments;

/// <summary>
/// Arguments used by <see cref="PartyFollowChatCommandPlugIn"/>.
/// </summary>
public class PartyFollowChatCommandArgs : ArgumentsBase
{
    /// <summary>
    /// Gets or sets the character name of the party member to follow.
    /// </summary>
    [Argument("char")]
    [ValueReference(ChatCommandValueReference.CharacterName)]
    public string? CharacterName { get; set; }
}
