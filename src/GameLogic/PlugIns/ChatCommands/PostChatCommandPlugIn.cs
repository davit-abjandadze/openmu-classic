// <copyright file="PostChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A chat command plugin which handles post commands by sending a blue system message to all players.
/// </summary>
[Guid("ED2523C1-F66D-4B53-814E-D2FC0C1F46C0")]
[PlugIn]
[Display(Name = nameof(PlugInResources.PostChatCommandPlugIn_Name), Description = nameof(PlugInResources.PostChatCommandPlugIn_Description), ResourceType = typeof(PlugInResources))]
[ChatCommandHelp(CommandKey, CharacterStatus.Normal)]
public class PostChatCommandPlugIn : IChatCommandPlugIn
{
    private const string PostTag = "[POST]";

    private const string CommandKey = "/post";

    /// <inheritdoc />
    public string Key => CommandKey;

    /// <inheritdoc />
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    public async ValueTask HandleCommandAsync(Player player, string command)
    {
        var regex = new Regex(Regex.Escape(CommandKey));
        var message = regex.Replace(command, string.Empty, 1)?.Trim();

        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        if (player.SelectedCharacter?.Name is not { } name)
        {
            return;
        }

        var remainingChatBan = (player.Account?.ChatBanUntil ?? default) - DateTime.UtcNow;
        if (remainingChatBan > TimeSpan.Zero)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ChatBanMinutesRemaining), (int)Math.Ceiling(remainingChatBan.TotalMinutes)).ConfigureAwait(false);
            return;
        }

        await player.GameContext.SendGlobalChatMessageAsync(name, FormatPost(message), ChatMessageType.Gens).ConfigureAwait(false);
        if (player.GameContext.PlugInManager.GetPlugInPoint<IPostMessageSentPlugIn>() is { } plugInPoint)
        {
            await plugInPoint.PostMessageSentAsync(player, message).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Formats the text of a post as it appears in the chat: the post tag, then the message.
    /// The author's name goes out as the sender of the chat message, because the client takes
    /// the sender as the whisper target when a player clicks on the line.
    /// </summary>
    /// <param name="message">The posted message.</param>
    /// <returns>The text shown in the chat.</returns>
    internal static string FormatPost(string message) => $"{PostTag} {message}";
}