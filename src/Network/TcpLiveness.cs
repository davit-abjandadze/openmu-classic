// <copyright file="TcpLiveness.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Network;

using System.Buffers.Binary;
using System.Net.Sockets;

/// <summary>
/// Notices that the other side of a TCP connection isn't reachable anymore.
/// </summary>
internal static class TcpLiveness
{
    /// <summary>
    /// The protocol level of TCP options, <c>IPPROTO_TCP</c>.
    /// </summary>
    private const int TcpLevel = 6;

    /// <summary>
    /// The option <c>TCP_INFO</c> of Linux.
    /// </summary>
    private const int LinuxTcpInfo = 11;

    /// <summary>
    /// The option <c>TCP_USER_TIMEOUT</c> of Linux.
    /// </summary>
    private const int LinuxUserTimeout = 18;

    /// <summary>
    /// The part of the <c>struct tcp_info</c> of Linux which is needed; it exists since Linux 2.6.
    /// </summary>
    private const int LinuxTcpInfoSize = 60;

    /// <summary>
    /// Lets the operating system end the connection when the other side doesn't confirm anything for the given time.
    /// Without it, that takes minutes when something was sent, and never happens when nothing was sent.
    /// </summary>
    /// <param name="socket">The socket.</param>
    /// <param name="timeout">The time after which the connection is given up.</param>
    public static void SetTimeout(Socket socket, TimeSpan timeout)
    {
        // An idle connection is checked every few seconds, so that a dead one is known when the client connects again,
        // see GetUnansweredTime. In the game, there is always something to confirm, so that nothing is added there.
        const int checkInterval = 4;
        socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
        socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, checkInterval);
        socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, checkInterval);
        socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, (int)Math.Max(1, timeout.TotalSeconds / checkInterval));
        if (OperatingSystem.IsLinux())
        {
            Span<byte> milliseconds = stackalloc byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(milliseconds, (int)timeout.TotalMilliseconds);
            socket.SetRawSocketOption(TcpLevel, LinuxUserTimeout, milliseconds);
        }
    }

    /// <summary>
    /// Gets the time for which the other side hasn't confirmed anything, although there is something to confirm.
    /// </summary>
    /// <param name="socket">The socket.</param>
    /// <returns>The time; <see cref="TimeSpan.Zero"/> when everything is confirmed or when it's unknown.</returns>
    public static TimeSpan GetUnansweredTime(Socket socket)
    {
        if (!OperatingSystem.IsLinux())
        {
            return TimeSpan.Zero;
        }

        try
        {
            Span<byte> info = stackalloc byte[LinuxTcpInfoSize];
            return socket.GetRawSocketOption(TcpLevel, LinuxTcpInfo, info) < LinuxTcpInfoSize
                ? TimeSpan.Zero
                : ReadUnansweredTime(info);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            // It was closed in the meantime.
            return TimeSpan.Zero;
        }
    }

    /// <summary>
    /// Reads the time from the <c>struct tcp_info</c> of Linux.
    /// </summary>
    /// <param name="info">The structure.</param>
    /// <returns>The time.</returns>
    internal static TimeSpan ReadUnansweredTime(ReadOnlySpan<byte> info)
    {
        // A quiet connection may have got its last confirmation long ago. So something which was sent just now, and
        // also a single lost packet, doesn't count: it has to be repeated without success first.
        const int minimumRepetitions = 2;
        var repetitions = info[2]; // tcpi_retransmits: unanswered repetitions of sent data
        var probes = info[3]; // tcpi_probes: unanswered checks of an idle connection
        var sinceLastConfirmation = BinaryPrimitives.ReadUInt32LittleEndian(info[56..]); // tcpi_last_ack_recv
        return repetitions >= minimumRepetitions || probes >= minimumRepetitions
            ? TimeSpan.FromMilliseconds(sinceLastConfirmation)
            : TimeSpan.Zero;
    }
}
