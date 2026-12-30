// <copyright file="DisconnectLogTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Buffers;
using System.IO.Pipelines;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.GameServer.RemoteView;
using MUnique.OpenMU.Network;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;
using Nito.AsyncEx;

/// <summary>
/// Tests for the line in the log which tells why the connection of a player ended.
/// </summary>
[TestFixture]
public class DisconnectLogTests
{
    private readonly List<string> _lines = new();

    /// <summary>
    /// Forgets the lines of the last test.
    /// </summary>
    [SetUp]
    public void SetUp() => this._lines.Clear();

    /// <summary>
    /// The connection got lost. The line names the account, the reason and the error, once.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task LostConnectionAsync()
    {
        var connection = new TestConnection();
        var player = await this.CreatePlayerAsync(connection).ConfigureAwait(false);
        connection.End = new ConnectionEnd(ConnectionEndReason.Timeout, "SocketException", SocketError.TimedOut, 110);

        await connection.RaiseDisconnectedAsync().ConfigureAwait(false);
        await player.DisposeAsync().ConfigureAwait(false);

        var line = this._lines.Single(l => l.StartsWith("Connection ended"));
        Assert.That(line, Does.Contain("account=hero, "));
        Assert.That(line, Does.Contain($"connection={connection.Id}"));
        Assert.That(line, Does.Contain("reason=Timeout, cause=-, "));
        Assert.That(line, Does.Contain("duration=12.5 s"));
        Assert.That(line, Does.Contain("lastPacketAt=2026-12-29 10:25:28.026, lastPacketType=C1 F3 00"));
        Assert.That(line, Does.Contain("socketError=TimedOut, nativeError=110"));
        Assert.That(line, Does.Not.Contain("203.0.113.7"), "Addresses don't belong there.");
    }

    /// <summary>
    /// The server ended the session. The line names the cause.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ServerKicksAsync()
    {
        var connection = new TestConnection();
        var player = await this.CreatePlayerAsync(connection).ConfigureAwait(false);

        await player.DisconnectAsync("speed hack").ConfigureAwait(false);
        await player.DisposeAsync().ConfigureAwait(false);

        var line = this._lines.Single(l => l.StartsWith("Connection ended"));
        Assert.That(line, Does.Contain("reason=ServerClosed, cause=speed hack, state=Disconnected"));
    }

    /// <summary>
    /// A client which isn't reachable anymore is closed without waiting for it.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task UnreachableClientAsync()
    {
        var connection = new TestConnection { UnansweredFor = TimeSpan.FromSeconds(9) };
        var player = await this.CreatePlayerAsync(connection).ConfigureAwait(false);
        Assert.That(player.UnansweredFor, Is.EqualTo(TimeSpan.FromSeconds(9)));

        await player.DisconnectUnreachableAsync("logged in again").ConfigureAwait(false);

        Assert.That(connection.Connected, Is.False);
        Assert.That(player.PlayerState.CurrentState.IsDisconnectedOrFinished(), Is.True);
        Assert.That(this._lines.Single(l => l.StartsWith("Connection ended")), Does.Contain("cause=logged in again").And.Contain("unansweredFor=9.0 s"));
        await player.DisposeAsync().ConfigureAwait(false);
    }

    private async Task<RemotePlayer> CreatePlayerAsync(IConnection connection)
    {
        var logger = new Mock<ILogger>();
        logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        logger.Setup(l => l.Log(It.IsAny<LogLevel>(), It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()))
            .Callback(new InvocationAction(i => this._lines.Add(i.Arguments[2].ToString()!)));
        var loggerFactory = new Mock<ILoggerFactory>();
        loggerFactory.Setup(f => f.CreateLogger(It.IsAny<string>())).Returns(logger.Object);
        var gameContext = new Mock<IGameServerContext>();
        gameContext.Setup(c => c.PersistenceContextProvider).Returns(new Mock<IPersistenceContextProvider> { DefaultValue = DefaultValue.Mock }.Object);
        gameContext.Setup(c => c.Configuration).Returns(new GameConfiguration());
        gameContext.Setup(c => c.PlugInManager).Returns(new PlugInManager(null, loggerFactory.Object, null, null));
        gameContext.Setup(c => c.LoggerFactory).Returns(loggerFactory.Object);
        var player = new RemotePlayer(gameContext.Object, connection, new ClientVersion(1, 0, ClientLanguage.Invariant))
        {
            Account = new Persistence.BasicModel.Account { LoginName = "hero" },
        };
        await player.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        return player;
    }

    private sealed class TestConnection : IConnection, IConnectionDiagnostics
    {
        /// <inheritdoc />
        public event AsyncEventHandler<ReadOnlySequence<byte>>? PacketReceived
        {
            add { /* not raised */ }
            remove { /* not raised */ }
        }

        /// <inheritdoc />
        public event AsyncEventHandler? Disconnected;

        /// <inheritdoc />
        public Guid Id { get; } = Guid.NewGuid();

        /// <inheritdoc />
        public bool Connected { get; private set; } = true;

        /// <inheritdoc />
        public EndPoint? EndPoint { get; } = new IPEndPoint(IPAddress.Parse("203.0.113.7"), 1);

        /// <inheritdoc />
        public EndPoint? LocalEndPoint => null;

        /// <inheritdoc />
        public PipeWriter Output { get; } = new Pipe().Writer;

        /// <inheritdoc />
        public AsyncLock OutputLock { get; } = new();

        /// <inheritdoc />
        public ConnectionEnd? End { get; set; }

        /// <inheritdoc />
        public TimeSpan OpenFor => TimeSpan.FromSeconds(12.5);

        /// <inheritdoc />
        public ReceivedPacketInfo? LastReceivedPacket => new(new DateTime(2026, 12, 29, 10, 25, 28, 26, DateTimeKind.Utc), "C1 F3 00");

        /// <inheritdoc />
        public TimeSpan UnansweredFor { get; set; }

        /// <summary>Raises the event.</summary>
        /// <returns>The task.</returns>
        public async Task RaiseDisconnectedAsync()
        {
            this.Connected = false;
            await this.Disconnected.SafeInvokeAsync().ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async ValueTask DisconnectAsync() => await this.RaiseDisconnectedAsync().ConfigureAwait(false);

        /// <inheritdoc />
        public Task BeginReceiveAsync() => Task.CompletedTask;

        /// <inheritdoc />
        public void AddCaptureSink(IPacketCaptureSink sink)
        {
            // not needed
        }

        /// <inheritdoc />
        public void RemoveCaptureSink(IPacketCaptureSink sink)
        {
            // not needed
        }

        /// <inheritdoc />
        public void Dispose()
        {
            // nothing to dispose
        }
    }
}
