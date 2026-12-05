// <copyright file="ChatItemLinks.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.RemoteView;

using System.Globalization;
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
    private const string LinkStart = "{item:";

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

        var resolved = false;
        return LinkRegex().Replace(message, match =>
        {
            if (resolved || !byte.TryParse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var slot))
            {
                return string.Empty;
            }

            resolved = true;
            if (getSenderItem(slot) is not { } item)
            {
                return string.Empty;
            }

            Span<byte> data = stackalloc byte[serializer.NeededSpace];
            var size = serializer.SerializeItem(data, item);
            return LinkStart + Convert.ToHexString(data[..size]) + "}";
        });
    }

    [GeneratedRegex(@"\{item:([^{}]{0,40})\}", RegexOptions.CultureInvariant)]
    private static partial Regex LinkRegex();
}
