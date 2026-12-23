// <copyright file="LegendChatSender.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Legend;

/// <summary>
/// The sender of a message of the Legend chat (see <see cref="LegendPlugIn"/>). It travels between the game servers like a
/// message of the world chat, and the prefix of its sender tells them to show it as Legend chat.
/// </summary>
/// <remarks>
/// Only the server creates such a sender. The prefix is no letter or digit, so no character name of the default
/// <c>CharacterNameRegex</c> can start with it.
/// </remarks>
public static class LegendChatSender
{
    /// <summary>
    /// The prefix of the names of senders of the Legend chat.
    /// </summary>
    private const char Prefix = '\u2605';

    /// <summary>
    /// Creates the sender for a character.
    /// </summary>
    /// <param name="characterName">The name of the character.</param>
    /// <returns>The name with the prefix.</returns>
    public static string Create(string characterName) => Prefix + characterName;

    /// <summary>
    /// Determines whether the sender of a world chat message wrote it in the Legend chat.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <returns><c>true</c>, if the message belongs to the Legend chat.</returns>
    public static bool IsLegend(string sender) => sender.Length > 1 && sender[0] == Prefix;

    /// <summary>
    /// Gets the character name of a sender without the prefix.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <returns>The character name.</returns>
    public static string GetName(string sender) => IsLegend(sender) ? sender[1..] : sender;
}
