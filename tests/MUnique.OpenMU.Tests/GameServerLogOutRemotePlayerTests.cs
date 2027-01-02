// <copyright file="GameServerLogOutRemotePlayerTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.GameServer.MessageHandler;
using MUnique.OpenMU.GameServer.MessageHandler.Login;
using MUnique.OpenMU.GameServer.RemoteView;
using MUnique.OpenMU.GameServer.RemoteView.Login;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Network;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.PlugIns;
using Pipelines.Sockets.Unofficial;

/// <summary>
/// Tests for <see cref="GameServer.LogOutAccountAsync"/> with a player who is connected over the network.
/// </summary>
[TestFixture]
[NonParallelizable]
public class GameServerLogOutRemotePlayerTests
{
    private const string LoginName = "player";

    private GameServer _gameServer = null!;

    private TcpListener _listener = null!;

    private Socket _client = null!;

    /// <summary>Creates the game server and connects a client.</summary>
    /// <returns>The task.</returns>
    [SetUp]
    public async Task SetUpAsync()
    {
        TestPacketHandler.Count = 0;
        TestPacketHandler.Action = _ => ValueTask.CompletedTask;
        this._gameServer = TestGameServers.Create(TestGameServers.CreateStartableConfiguration());
        this._gameServer.Context.PlugInManager.RegisterPlugIn<IPacketHandlerPlugIn, TestPacketHandler>();
        this._gameServer.Context.PlugInManager.RegisterPlugIn<IViewPlugIn, LogoutPlugIn>();
        this._gameServer.Context.PlugInManager.RegisterPlugIn<IViewPlugIn, ShowAccountUsedElsewherePlugIn>();
        this._listener = new TcpListener(IPAddress.Loopback, 0);
        this._listener.Start();
        this._client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ReceiveBufferSize = 1024 };
        await this._client.ConnectAsync(this._listener.LocalEndpoint).ConfigureAwait(false);
    }

    /// <summary>Disposes the game server and the connection.</summary>
    /// <returns>The task.</returns>
    [TearDown]
    public async Task TearDownAsync()
    {
        this._client.Dispose();
        this._listener.Stop();
        await this._gameServer.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// The packet which is being handled is finished before the player is removed from the game, and packets which
    /// arrive after it aren't handled anymore. Otherwise, both would change the inventory at the same time.
    /// The client always gets the message which sends it to the login screen, also when it doesn't close the connection.
    /// </summary>
    /// <param name="clientCloses">If set to <c>true</c>, the client closes the connection after the message, like the real one.</param>
    /// <returns>The task.</returns>
    [TestCase(true)]
    [TestCase(false)]
    [Repeat(2)]
    public async Task RunningPacketIsFinishedFirstAsync(bool clientCloses)
    {
        var (player, _) = await this.AddPlayerAsync().ConfigureAwait(false);
        var finish = new TaskCompletionSource();
        State? stateAtTheEnd = null;
        TestPacketHandler.Action = async handlingPlayer =>
        {
            await finish.Task.ConfigureAwait(false);
            stateAtTheEnd = handlingPlayer.PlayerState.CurrentState;
        };
        await this.SendPacketAsync().ConfigureAwait(false);
        await WaitUntilAsync(() => TestPacketHandler.Count == 1).ConfigureAwait(false);

        var logout = this._gameServer.LogOutAccountAsync(LoginName).AsTask();
        await this.SendPacketAsync().ConfigureAwait(false);
        await Task.Delay(500).ConfigureAwait(false);
        Assert.That(logout.IsCompleted, Is.False);

        var receive = this.ReceiveAsync(clientCloses);
        finish.SetResult();
        Assert.That(await logout.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false), Is.True);
        await Task.Delay(200).ConfigureAwait(false);

        Assert.That(stateAtTheEnd, Is.EqualTo(PlayerState.Authenticated));
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
        Assert.That(TestPacketHandler.Count, Is.EqualTo(1), "The packet which came after the logout isn't handled.");
        Assert.That(await this._gameServer.Context.GetPlayersAsync().ConfigureAwait(false), Is.Empty);
        Assert.That(await receive.ConfigureAwait(false), Is.EqualTo(new byte[] { 0xC3, 0x05, 0xF1, 0x02, 0x02 }), "The client goes to its login screen.");
    }

    /// <summary>
    /// When the player logs in on another device, the client gets told why it goes to the login screen. Other clients
    /// don't know that packet, so they only get the logout.
    /// </summary>
    /// <param name="isOldClient">If set to <c>true</c>, the client doesn't report the origin of its login.</param>
    /// <returns>The task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task SessionEndsForNewLoginAsync(bool isOldClient)
    {
        var (player, _) = await this.AddPlayerAsync().ConfigureAwait(false);
        player.LoginOrigin = isOldClient ? null : new LoginOrigin(true, Guid.NewGuid());
        byte[] logout = [0xC3, 0x05, 0xF1, 0x02, 0x02];
        byte[] expected = isOldClient ? logout : [0xC1, 0x05, 0xF1, 0x07, 0x00, .. logout];

        var receive = this.ReceiveAsync(expected.Length);
        Assert.That(await this._gameServer.EndSessionForNewLoginAsync(LoginName).AsTask().WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false), Is.True);

        Assert.That(await receive.ConfigureAwait(false), Is.EqualTo(expected));
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
        Assert.That(await this._gameServer.EndSessionForNewLoginAsync(LoginName).ConfigureAwait(false), Is.False);
    }

    /// <summary>
    /// The client reports the origin before the login. The one of a running session can't be changed anymore.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OriginIsRememberedAtLoginScreenAsync()
    {
        var handler = new LoginOriginHandlerPlugIn();
        var clientId = Guid.NewGuid();
        var player = new LoginTestPlayer(this._gameServer.Context);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);

        await handler.HandlePacketAsync(player, CreatePacket(true)[..20]).ConfigureAwait(false);
        Assert.That(player.LoginOrigin, Is.Null);
        await handler.HandlePacketAsync(player, CreatePacket(true)).ConfigureAwait(false);
        Assert.That(player.LoginOrigin, Is.EqualTo(new LoginOrigin(true, clientId)));
        await handler.HandlePacketAsync(player, CreatePacket(false)).ConfigureAwait(false);
        Assert.That(player.LoginOrigin, Is.EqualTo(new LoginOrigin(false, clientId)));

        await player.PlayerState.TryAdvanceToAsync(PlayerState.Authenticated).ConfigureAwait(false);
        await handler.HandlePacketAsync(player, CreatePacket(true)).ConfigureAwait(false);
        Assert.That(player.LoginOrigin, Is.EqualTo(new LoginOrigin(false, clientId)));

        byte[] CreatePacket(bool isTyped) => [0xC1, 21, 0xF1, 0x07, isTyped ? (byte)1 : (byte)0, .. clientId.ToByteArray()];
    }

    /// <summary>
    /// A client which is frozen doesn't receive anything, so the server can't send to it anymore. The player is removed
    /// from the game anyway, also when the server is waiting for the client while it handles a packet.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task FrozenClientIsLoggedOutAsync()
    {
        var (player, connection) = await this.AddPlayerAsync().ConfigureAwait(false);
        long sent = 0;
        var isHandled = false;
        TestPacketHandler.Action = async _ =>
        {
            using var handled = new ActionOnDispose(() => isHandled = true);
            while (connection.Connected)
            {
                await connection.SendAsync(() =>
                {
                    connection.Output.GetSpan(1000)[..1000].Clear();
                    return 1000;
                }).ConfigureAwait(false);
                Interlocked.Increment(ref sent);
            }
        };
        await this.SendPacketAsync().ConfigureAwait(false);
        await WaitUntilAsync(() => Interlocked.Read(ref sent) > 0).ConfigureAwait(false);

        // Until the buffers of both sides are full.
        long before;
        do
        {
            before = Interlocked.Read(ref sent);
            await Task.Delay(500).ConfigureAwait(false);
        }
        while (before != Interlocked.Read(ref sent));

        Assert.That(isHandled, Is.False);

        Assert.That(await this._gameServer.LogOutAccountAsync(LoginName).AsTask().WaitAsync(TimeSpan.FromSeconds(14)).ConfigureAwait(false), Is.True);

        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
        Assert.That(await this._gameServer.Context.GetPlayersAsync().ConfigureAwait(false), Is.Empty);
        Assert.That(isHandled, Is.True, "The packet doesn't wait for the client anymore.");
    }

    /// <summary>
    /// A packet whose handling never ends, e.g. because of a deadlock, holds up the removal of the player, too. The
    /// session is given up then, and the client is disconnected. The next logout finds nobody.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task HangingPacketIsGivenUpAsync()
    {
        var (player, connection) = await this.AddPlayerAsync().ConfigureAwait(false);
        var finish = new TaskCompletionSource();
        TestPacketHandler.Action = async _ => await finish.Task.ConfigureAwait(false);
        await this.SendPacketAsync().ConfigureAwait(false);
        await WaitUntilAsync(() => TestPacketHandler.Count == 1).ConfigureAwait(false);

        Assert.That(await this._gameServer.LogOutAccountAsync(LoginName).AsTask().WaitAsync(TimeSpan.FromSeconds(14)).ConfigureAwait(false), Is.True);

        Assert.That(await this._gameServer.Context.GetPlayersAsync().ConfigureAwait(false), Is.Empty);
        Assert.That(connection.Connected, Is.False);
        Assert.That(await this._gameServer.LogOutAccountAsync(LoginName).ConfigureAwait(false), Is.False);

        finish.SetResult();
        await WaitUntilAsync(() => player.PlayerState.CurrentState == PlayerState.Finished).ConfigureAwait(false);
        Assert.That(await player.SaveProgressAsync().ConfigureAwait(false), Is.False);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(50).ConfigureAwait(false);
        }

        Assert.That(condition(), Is.True);
    }

    private async ValueTask<(RemotePlayer Player, IConnection Connection)> AddPlayerAsync()
    {
        var socketConnection = SocketConnection.Create(await this._listener.AcceptSocketAsync().ConfigureAwait(false));
        var connection = new Connection(socketConnection, null, null, new NullLogger<Connection>());
        var player = new RemotePlayer((IGameServerContext)this._gameServer.Context, connection, new ClientVersion(6, 3, ClientLanguage.English))
        {
            Account = new Persistence.BasicModel.Account { LoginName = LoginName },
        };
        await this._gameServer.Context.AddPlayerAsync(player).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.Authenticated).ConfigureAwait(false);
        _ = connection.BeginReceiveAsync();
        return (player, connection);
    }

    private async Task SendPacketAsync()
        => await this._client.SendAsync(new byte[] { 0xC1, 0x03, TestPacketHandler.Code }, SocketFlags.None).ConfigureAwait(false);

    private async Task<byte[]> ReceiveAsync(bool close)
    {
        var buffer = new byte[100];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var length = await this._client.ReceiveAsync(buffer, SocketFlags.None, timeout.Token).ConfigureAwait(false);
        if (close)
        {
            this._client.Close();
        }

        return buffer[..length];
    }

    private async Task<byte[]> ReceiveAsync(int length)
    {
        var buffer = new byte[length];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        for (var received = 0; received < length;)
        {
            received += await this._client.ReceiveAsync(buffer.AsMemory(received), SocketFlags.None, timeout.Token).ConfigureAwait(false);
        }

        this._client.Close();
        return buffer;
    }

    /// <summary>
    /// A packet handler which counts its packets and does what the test wants.
    /// </summary>
    [PlugIn]
    [Guid("0C1F2B0B-6B7D-4C0E-9A55-6B7C4C7B5E11")]
    private sealed class TestPacketHandler : IPacketHandlerPlugIn
    {
        /// <summary>The code of the packet.</summary>
        public const byte Code = 0xEE;

        /// <summary>Gets or sets the number of handled packets.</summary>
        public static int Count { get; set; }

        /// <summary>Gets or sets what the handler does.</summary>
        public static Func<Player, ValueTask> Action { get; set; } = _ => ValueTask.CompletedTask;

        /// <inheritdoc />
        public byte Key => Code;

        /// <inheritdoc />
        public bool IsEncryptionExpected => false;

        /// <inheritdoc />
        public ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
        {
            Count++;
            return Action(player);
        }
    }

    private sealed class ActionOnDispose(Action action) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => action();
    }
}
