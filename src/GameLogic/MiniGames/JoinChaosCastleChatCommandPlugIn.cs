// <copyright file="JoinChaosCastleChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.MiniGames;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The chat command to join the Chaos Castle from anywhere while its entrance is open.
/// </summary>
[Guid("6F1C2A84-3B5D-4E9A-8C71-2D4E6F8A9B03")]
[PlugIn]
[Display(Name = "Chat command: /joincc", Description = "Joins the Chaos Castle from anywhere while its entrance is open.")]
[ChatCommandHelp(Command)]
public class JoinChaosCastleChatCommandPlugIn : JoinMiniGameChatCommandPlugInBase
{
    /// <summary>
    /// The chat command.
    /// </summary>
    internal const string Command = "/joincc";

    /// <inheritdoc />
    public override string Key => Command;

    /// <inheritdoc />
    protected override MiniGameType MiniGameType => MiniGameType.ChaosCastle;
}
