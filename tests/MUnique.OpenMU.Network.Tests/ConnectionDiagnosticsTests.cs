// <copyright file="ConnectionDiagnosticsTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Network.Tests;

using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using Pipelines.Sockets.Unofficial;

/// <summary>
/// Tests for what a <see cref="Connection"/> tells about its end.
/// </summary>
[TestFixture]
public class ConnectionDiagnosticsTests
{
    private TcpListener _listener = null!;
    private Socket _client = null!;
    private Connection _connection = null!;

    /// <summary>
    /// Connects a client over a real socket.
    /// </summary>
    /// <returns>The task.</returns>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._listener = new TcpListener(IPAddress.Loopback, 0);
        this._listener.Start();
        this._client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await this._client.ConnectAsync(this._listener.LocalEndpoint).ConfigureAwait(false);
        var socket = await this._listener.AcceptSocketAsync().ConfigureAwait(false);
        TcpLiveness.SetTimeout(socket, TimeSpan.FromSeconds(45));
        this._connection = new Connection(SocketConnection.Create(socket), null, null, new NullLogger<Connection>());
    }

    /// <summary>
    /// Closes everything.
    /// </summary>
    [TearDown]
    public void TearDown()
    {
        this._client.Dispose();
        this._connection.Dispose();
        this._listener.Stop();
    }

    /// <summary>
    /// The client closes the connection regularly. The last packet is known by its type, without its content.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ClientClosesAsync()
    {
        var receiving = this._connection.BeginReceiveAsync();
        Assert.That(this._connection.End, Is.Null);
        Assert.That(this._connection.LastReceivedPacket, Is.Null);
        await this._client.SendAsync(new byte[] { 0xC1, 0x05, 0xF3, 0x03, 0x77 }).ConfigureAwait(false);
        this._client.Shutdown(SocketShutdown.Both);
        this._client.Close();
        await receiving.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);

        Assert.That(this._connection.End, Is.EqualTo(new ConnectionEnd(ConnectionEndReason.ClientClosed)));
        Assert.That(this._connection.LastReceivedPacket?.Type, Is.EqualTo("C1 F3 03"));
        Assert.That(this._connection.LastReceivedPacket?.Timestamp, Is.EqualTo(DateTime.UtcNow).Within(TimeSpan.FromSeconds(15)));
        Assert.That(this._connection.UnansweredFor, Is.EqualTo(TimeSpan.Zero));
    }

    /// <summary>
    /// The connection is reset, e.g. because the client crashed.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ConnectionIsResetAsync()
    {
        var receiving = this._connection.BeginReceiveAsync();
        this._client.LingerState = new LingerOption(true, 0);
        this._client.Close();
        await receiving.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);

        Assert.That(this._connection.End?.Reason, Is.EqualTo(ConnectionEndReason.Reset));
    }

    /// <summary>
    /// The server closes the connection, also while it's reading from it.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ServerClosesAsync()
    {
        var receiving = this._connection.BeginReceiveAsync();
        await this._connection.DisconnectAsync().ConfigureAwait(false);
        await receiving.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);

        Assert.That(this._connection.End, Is.EqualTo(new ConnectionEnd(ConnectionEndReason.ServerClosed)));
    }

    /// <summary>
    /// The client sends something which isn't a packet.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ClientSendsGarbageAsync()
    {
        var receiving = this._connection.BeginReceiveAsync();
        await this._client.SendAsync(new byte[] { 0x47, 0x45, 0x54, 0x20, 0x2F }).ConfigureAwait(false);
        await receiving.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);

        Assert.That(this._connection.End?.Reason, Is.EqualTo(ConnectionEndReason.ProtocolError));
        Assert.That(this._connection.End?.ExceptionTypes, Is.EqualTo(nameof(InvalidPacketHeaderException)));
    }

    /// <summary>
    /// The reasons of the errors of the operating system.
    /// </summary>
    /// <param name="error">The error of the socket.</param>
    /// <param name="expected">The expected reason.</param>
    [TestCase(SocketError.TimedOut, ConnectionEndReason.Timeout)]
    [TestCase(SocketError.ConnectionReset, ConnectionEndReason.Reset)]
    [TestCase(SocketError.OperationAborted, ConnectionEndReason.ServerClosed)]
    [TestCase(SocketError.HostUnreachable, ConnectionEndReason.NetworkError)]
    public void ReasonOfSocketError(SocketError error, ConnectionEndReason expected)
    {
        var end = ConnectionEnd.FromException(new IOException("text with an address", new SocketException((int)error)));

        Assert.That(end.Reason, Is.EqualTo(expected));
        Assert.That(end.SocketError, Is.EqualTo(error));
        Assert.That(end.NativeError, Is.Not.Null);
        Assert.That(end.ExceptionTypes, Is.EqualTo("IOException > SocketException"));
        Assert.That(end.ToString(), Does.Not.Contain("address"));
    }

    /// <summary>
    /// The type of a packet never contains a part of its content, e.g. of a chat message.
    /// </summary>
    /// <param name="packet">The packet as hexadecimal text.</param>
    /// <param name="expected">The expected type.</param>
    [TestCase("C10D0053656372657421", "C1 00")]
    [TestCase("C10CF10153656372", "C1 F1 01")]
    [TestCase("C2000DF30353656372", "C2 F3 03")]
    [TestCase("C40009DD5365", "C4 DD")]
    [TestCase("C103F3", "C1 F3")]
    [TestCase("C102", "C1")]
    [TestCase("", "")]
    public void PacketType(string packet, string expected)
    {
        var packed = ReceivedPacketInfo.PackType(new ReadOnlySequence<byte>(Convert.FromHexString(packet)));

        Assert.That(ReceivedPacketInfo.UnpackType(packed), Is.EqualTo(expected == string.Empty ? "00" : expected));
    }

    /// <summary>
    /// A client counts as unreachable only when repeated data isn't confirmed, not because it was quiet before.
    /// </summary>
    /// <param name="repetitions">The unanswered repetitions of data.</param>
    /// <param name="probes">The unanswered checks of an idle connection.</param>
    /// <param name="milliseconds">The time since the last confirmation.</param>
    /// <param name="expected">The expected time in milliseconds.</param>
    [TestCase(0, 0, 60000, 0)]
    [TestCase(1, 0, 15000, 0)]
    [TestCase(0, 1, 15000, 0)]
    [TestCase(2, 0, 9000, 9000)]
    [TestCase(5, 0, 30000, 30000)]
    [TestCase(0, 2, 22000, 22000)]
    [TestCase(2, 0, 700, 700)]
    public void UnansweredTime(byte repetitions, byte probes, int milliseconds, int expected)
    {
        var info = new byte[60];
        info[2] = repetitions;
        info[3] = probes;
        BinaryPrimitives.WriteInt32LittleEndian(info.AsSpan(56), milliseconds);

        Assert.That(TcpLiveness.ReadUnansweredTime(info), Is.EqualTo(TimeSpan.FromMilliseconds(expected)));
    }
}
