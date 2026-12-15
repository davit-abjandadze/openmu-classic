// <copyright file="PartyLeaderChatCommandArgs.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands.Arguments;

/// <summary>
/// Arguments used by <see cref="PartyLeaderChatCommandPlugIn"/>.
/// </summary>
public class PartyLeaderChatCommandArgs : ArgumentsBase
{
    /// <summary>
    /// Gets or sets the character name of the party member who should become the party master.
    /// </summary>
    [Argument("char")]
    [ValueReference(ChatCommandValueReference.CharacterName)]
    public string? CharacterName { get; set; }
}
