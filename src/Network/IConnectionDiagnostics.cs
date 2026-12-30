// <copyright file="IConnectionDiagnostics.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Network;

/// <summary>
/// What a connection can tell about itself, so that a lost connection can be explained afterwards.
/// Nothing of it contains data of a packet.
/// </summary>
public interface IConnectionDiagnostics
{
    /// <summary>
    /// Gets the reason why the connection ended, or <c>null</c> as long as it's open.
    /// </summary>
    ConnectionEnd? End { get; }

    /// <summary>
    /// Gets the time since the connection was opened.
    /// </summary>
    TimeSpan OpenFor { get; }

    /// <summary>
    /// Gets the last packet which was received, or <c>null</c> if there was none.
    /// </summary>
    ReceivedPacketInfo? LastReceivedPacket { get; }

    /// <summary>
    /// Gets the time for which the other side hasn't confirmed anything, although there is something to confirm.
    /// It's <see cref="TimeSpan.Zero"/> when everything is confirmed, or when the operating system doesn't tell it.
    /// </summary>
    /// <remarks>
    /// The other side confirms received data by itself, even when its program is busy. So it's not reachable
    /// anymore when that doesn't happen for several seconds.
    /// </remarks>
    TimeSpan UnansweredFor { get; }
}
