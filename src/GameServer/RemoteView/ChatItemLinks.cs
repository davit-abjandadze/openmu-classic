// <copyright file="ChatItemLinks.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.RemoteView;

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MUnique.OpenMU.DataModel.Entities;

/// <summary>
/// Resolves the item links of chat messages for the open source client.
/// </summary>
/// <remarks>
/// The client writes a link to an item of the sender's inventory as <c>{item:&lt;slot&gt;}</c> into the message.
/// Before the message reaches a receiver, the first such link is replaced by <c>{item:&lt;hex&gt;}</c>,
/// the item of that slot serialized as in the inventory packets, so the receiving client can show its tooltip.
/// The item is always taken from the sender's inventory here: any other link, also one which already
/// carries item data, is removed, so a client can't show an item which doesn't exist.
/// </remarks>
internal static partial class ChatItemLinks
{
    /// <summary>
    /// The longest message a chat packet can carry, in bytes. The size of the packet is a single byte;
    /// its header, the sender's name and the terminator of the message take 14 bytes of it.
    /// </summary>
    internal const int MaximumMessageBytes = byte.MaxValue - 14;

    private const string LinkStart = "{item:";

    private const string LinkEnd = "}";

    /// <summary>
    /// Resolves the item links of the message for the receiver.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="senderName">The character name of the sender.</param>
    /// <param name="receiver">The receiver of the message.</param>
    /// <returns>The message with the first link resolved and all other links removed.</returns>
    public static string Resolve(string message, string senderName, RemotePlayer receiver)
    {
        if (!message.Contains(LinkStart, StringComparison.Ordinal))
        {
            return message;
        }

        var sender = receiver.GameContext.GetPlayerByCharacterName(senderName);
        return Resolve(message, slot => sender?.Inventory?.GetItem(slot), receiver.ItemSerializer);
    }

    /// <summary>
    /// Resolves the item links of the message.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="getSenderItem">Gets the item of an inventory slot of the sender.</param>
    /// <param name="serializer">The item serializer of the receiver.</param>
    /// <returns>The message with the first link resolved and all other links removed.</returns>
    internal static string Resolve(string message, Func<byte, Item?> getSenderItem, IItemSerializer serializer)
    {
        if (!message.Contains(LinkStart, StringComparison.Ordinal))
        {
            return message;
        }

        var link = LinkRegex().Match(message);
        if (!link.Success)
        {
            return RemoveLinks(message);
        }

        var textBeforeLink = message[..link.Index];
        var textAfterLink = message[(link.Index + link.Length)..];
        if (!byte.TryParse(link.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var slot)
            || getSenderItem(slot) is not { } item)
        {
            return RemoveLinks(textBeforeLink + textAfterLink);
        }

        Span<byte> data = stackalloc byte[serializer.NeededSpace];
        var size = serializer.SerializeItem(data, item);
        return RemoveLinks(textBeforeLink) + LinkStart + Convert.ToHexString(data[..size]) + LinkEnd + RemoveLinks(textAfterLink);
    }

    /// <summary>
    /// Shortens a message which is too long for a chat packet, so that it's never sent with a wrong size.
    /// A resolved link stays whole: the text after it is cut first, then the text before it.
    /// </summary>
    /// <param name="message">The message with its links resolved.</param>
    /// <returns>The message, with at most <see cref="MaximumMessageBytes"/> bytes.</returns>
    internal static string ShortenToPacketSize(string message)
    {
        var excess = Encoding.UTF8.GetByteCount(message) - MaximumMessageBytes;
        if (excess <= 0)
        {
            return message;
        }

        var link = LinkRegex().Match(message);
        if (!link.Success)
        {
            return CutEnd(message, ref excess);
        }

        var textAfterLink = CutEnd(message[(link.Index + link.Length)..], ref excess);
        var textBeforeLink = CutEnd(message[..link.Index], ref excess);
        return textBeforeLink + link.Value + textAfterLink;
    }

    /// <summary>
    /// Removes all links, until not even the start of one is left: a removed link may have been put between
    /// the parts of another one, as in <c>{it{item:1}em:&lt;hex&gt;}</c>, which its removal would complete.
    /// </summary>
    private static string RemoveLinks(string text)
    {
        while (text.Contains(LinkStart, StringComparison.Ordinal))
        {
            text = LinkRegex().Replace(text, string.Empty).Replace(LinkStart, string.Empty, StringComparison.Ordinal);
        }

        return text;
    }

    private static string CutEnd(string text, ref int excessBytes)
    {
        var length = text.Length;
        while (excessBytes > 0 && length > 0)
        {
            Rune.DecodeLastFromUtf16(text.AsSpan(0, length), out var character, out var charCount);
            length -= charCount;
            excessBytes -= character.Utf8SequenceLength;
        }

        return text[..length];
    }

    [GeneratedRegex(@"\{item:([^{}]{0,40})\}", RegexOptions.CultureInvariant)]
    private static partial Regex LinkRegex();
}
