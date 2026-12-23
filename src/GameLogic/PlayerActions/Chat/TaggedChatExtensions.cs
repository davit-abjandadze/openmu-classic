// <copyright file="TaggedChatExtensions.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Chat;

using MUnique.OpenMU.GameLogic.Views;

/// <summary>
/// Extensions which show a message of a special chat, e.g. of the Heroes, in the chat window instead of the system messages.
/// </summary>
public static class TaggedChatExtensions
{
    /// <summary>The prefix with which the client shows a chat message in the color of the gens chat, which has no other use without gens.</summary>
    private const string Prefix = "$";

    /// <summary>
    /// Shows a message with a tag, which tells its chat, in the chat window of a player.
    /// </summary>
    /// <param name="receiver">The player who reads the message.</param>
    /// <param name="sender">The name of the character which wrote the message.</param>
    /// <param name="messageKey">The key of the localized text which adds the tag, with the message as its only argument.</param>
    /// <param name="message">The message.</param>
    public static ValueTask ShowTaggedChatMessageAsync(this Player receiver, string sender, string messageKey, string message)
    {
        var text = Prefix + receiver.GetLocalizedMessage(messageKey, message);
        return receiver.InvokeViewPlugInAsync<IChatViewPlugIn>(p => p.ChatMessageAsync(text, sender, ChatMessageType.Gens));
    }
}
