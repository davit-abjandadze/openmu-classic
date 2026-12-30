// <copyright file="DisconnectLog.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.RemoteView;

using System.Threading;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.Network;

/// <summary>
/// Writes one line when the connection of a player ends, which tells who it was and why it ended.
/// </summary>
/// <remarks>
/// It never contains the content of a packet, a password or an address.
/// </remarks>
internal sealed class DisconnectLog
{
    private readonly Player _player;
    private readonly IConnection _connection;
    private string? _account;
    private string? _character;
    private int _isWritten;

    /// <summary>
    /// Initializes a new instance of the <see cref="DisconnectLog"/> class.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="connection">The connection of the player.</param>
    public DisconnectLog(Player player, IConnection connection)
    {
        this._player = player;
        this._connection = connection;
    }

    /// <summary>
    /// Remembers the names. They're gone when the connection of a player ends who left the game before.
    /// </summary>
    /// <param name="account">The login name of the account.</param>
    /// <param name="character">The name of the character.</param>
    public void Remember(string? account, string? character)
    {
        if (!string.IsNullOrEmpty(account))
        {
            this._account = account;
        }

        if (!string.IsNullOrEmpty(character))
        {
            this._character = character;
        }
    }

    /// <summary>
    /// Writes the line, once per connection.
    /// </summary>
    public void Write()
    {
        if (Interlocked.Exchange(ref this._isWritten, 1) != 0)
        {
            return;
        }

        this.Remember(this._player.Account?.LoginName, this._player.SelectedCharacter?.Name);
        var diagnostics = this._connection as IConnectionDiagnostics;

        // As long as the connection is still open, it's this server which is about to close it.
        var end = diagnostics?.End ?? new ConnectionEnd(ConnectionEndReason.ServerClosed);
        var lastPacket = diagnostics?.LastReceivedPacket;
        this._player.Logger.LogInformation(
            "Connection ended: account={Account}, character={Character}, connection={ConnectionId}, reason={Reason}, cause={Cause}, state={State}, "
            + "duration={Duration:F1} s, lastPacketAt={LastPacketAt:yyyy-MM-dd HH:mm:ss.fff}, lastPacketType={LastPacketType}, unansweredFor={UnansweredFor:F1} s, "
            + "exception={ExceptionTypes}, socketError={SocketError}, nativeError={NativeError}",
            this._account ?? "-",
            this._character ?? "-",
            this._connection.Id,
            end.Reason,
            this._player.DisconnectCause ?? "-",
            this._player.PlayerState.CurrentState.Name,
            diagnostics?.OpenFor.TotalSeconds ?? 0,
            lastPacket?.Timestamp,
            lastPacket?.Type ?? "-",
            diagnostics?.UnansweredFor.TotalSeconds ?? 0,
            end.ExceptionTypes ?? "-",
            end.SocketError?.ToString() ?? "-",
            end.NativeError?.ToString() ?? "-");
    }
}
