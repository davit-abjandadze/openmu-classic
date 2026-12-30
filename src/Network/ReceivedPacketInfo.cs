// <copyright file="ReceivedPacketInfo.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Network;

using System.Buffers;

/// <summary>
/// The time and the type of a received packet, without its content.
/// </summary>
/// <param name="Timestamp">The time (UTC) when it was received.</param>
/// <param name="Type">The type of the packet, e.g. <c>C1 F3 03</c>.</param>
public readonly record struct ReceivedPacketInfo(DateTime Timestamp, string Type)
{
    /// <summary>
    /// Gets the header, the code and, if it's a part of the type, the sub code of a packet, packed into one number.
    /// </summary>
    /// <param name="packet">The packet.</param>
    /// <returns>The packed type, never <c>0</c>.</returns>
    internal static uint PackType(ReadOnlySequence<byte> packet)
    {
        Span<byte> start = stackalloc byte[5];
        var length = (int)Math.Min(packet.Length, start.Length);
        packet.Slice(0, length).CopyTo(start);
        start = start[..length];
        if (start.IsEmpty)
        {
            return 1u << 24;
        }

        var codeIndex = start[0] is 0xC2 or 0xC4 ? 3 : 2;
        if (start.Length <= codeIndex)
        {
            return (1u << 24) | start[0];
        }

        var code = start[codeIndex];

        // Login and characters: these sub codes name a step of the connection. Behind other codes, this byte may
        // already be a part of the content, e.g. of a chat message.
        var hasSubCode = code is 0xF1 or 0xF3 && start.Length > codeIndex + 1;
        return hasSubCode
            ? (3u << 24) | start[0] | ((uint)code << 8) | ((uint)start[codeIndex + 1] << 16)
            : (2u << 24) | start[0] | ((uint)code << 8);
    }

    /// <summary>
    /// Creates the text for the type which was packed by <see cref="PackType"/>.
    /// </summary>
    /// <param name="packedType">The packed type.</param>
    /// <returns>The text, e.g. <c>C1 F3 03</c>.</returns>
    internal static string UnpackType(uint packedType)
        => string.Join(' ', Enumerable.Range(0, (int)(packedType >> 24)).Select(i => ((byte)(packedType >> (8 * i))).ToString("X2")));
}
