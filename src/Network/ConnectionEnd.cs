// <copyright file="ConnectionEnd.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Network;

using System.IO;
using System.Net.Sockets;
using Pipelines.Sockets.Unofficial;

/// <summary>
/// The ways how a connection can end.
/// </summary>
public enum ConnectionEndReason
{
    /// <summary>
    /// This side closed the connection.
    /// </summary>
    ServerClosed,

    /// <summary>
    /// The other side closed the connection regularly.
    /// </summary>
    ClientClosed,

    /// <summary>
    /// The other side didn't answer anymore.
    /// </summary>
    Timeout,

    /// <summary>
    /// The connection was reset.
    /// </summary>
    Reset,

    /// <summary>
    /// The other side sent something which isn't a valid packet.
    /// </summary>
    ProtocolError,

    /// <summary>
    /// Another error of the network.
    /// </summary>
    NetworkError,
}

/// <summary>
/// The reason why a connection ended.
/// </summary>
/// <param name="Reason">The reason.</param>
/// <param name="ExceptionTypes">The types of the exception and its inner exceptions, if there was one. Not the messages, because they may contain addresses.</param>
/// <param name="SocketError">The error of the socket, if there was one.</param>
/// <param name="NativeError">The error code of the operating system, if there was one.</param>
public sealed record ConnectionEnd(ConnectionEndReason Reason, string? ExceptionTypes = null, SocketError? SocketError = null, int? NativeError = null)
{
    /// <summary>
    /// Finds out why a connection ended.
    /// </summary>
    /// <param name="exception">The exception which ended the reading, if there was one.</param>
    /// <returns>The reason.</returns>
    public static ConnectionEnd FromException(Exception? exception)
    {
        if (exception is null)
        {
            return new ConnectionEnd(ConnectionEndReason.ClientClosed);
        }

        var types = new List<string>();
        SocketException? socketException = null;
        for (var current = exception; current is not null && types.Count < 5; current = current.InnerException)
        {
            types.Add(current.GetType().Name);
            socketException ??= current as SocketException;
        }

        return new ConnectionEnd(FindReason(exception, socketException), string.Join(" > ", types), socketException?.SocketErrorCode, socketException?.NativeErrorCode);
    }

    private static ConnectionEndReason FindReason(Exception exception, SocketException? socketException)
    {
        switch (socketException?.SocketErrorCode)
        {
            case System.Net.Sockets.SocketError.TimedOut:
                return ConnectionEndReason.Timeout;
            case System.Net.Sockets.SocketError.ConnectionReset:
                return ConnectionEndReason.Reset;
            case System.Net.Sockets.SocketError.OperationAborted:
                return ConnectionEndReason.ServerClosed;
            case not null:
                return ConnectionEndReason.NetworkError;
        }

        return exception switch
        {
            ConnectionResetException => ConnectionEndReason.Reset,
            ConnectionAbortedException or ObjectDisposedException => ConnectionEndReason.ServerClosed,

            // The pipe was completed by this side while it was still being read.
            InvalidOperationException => ConnectionEndReason.ServerClosed,
            IOException => ConnectionEndReason.NetworkError,
            _ => ConnectionEndReason.ProtocolError,
        };
    }
}
