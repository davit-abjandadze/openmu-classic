// <copyright file="RemotePlayer.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.RemoteView;

using System.Buffers;
using System.Threading;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameServer.MessageHandler;
using MUnique.OpenMU.Network;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.PlugIns;
using Nito.AsyncEx;

/// <summary>
/// A player that is playing through a remote connection.
/// </summary>
public class RemotePlayer : Player, IClientVersionProvider, IHasIpAddress
{
    /// <summary>
    /// The maximum time for which a packet, which is being handled, is awaited when the client isn't reachable anymore.
    /// </summary>
    private static readonly TimeSpan MaximumWaitForPacket = TimeSpan.FromSeconds(5);

    private readonly byte[] _packetBuffer = new byte[0xFF];

    private readonly string? _ipAddress;

    private readonly DisconnectLog _disconnectLog;

    /// <summary>
    /// It's held while a packet is handled. The persistence lock isn't enough for that, because a handler may release
    /// it for a moment, e.g. to take the locks of two players in the right order.
    /// </summary>
    private readonly AsyncLock _packetLock = new();

    private ClientVersion _clientVersion;

    private volatile bool _ignoresPackets;

    /// <summary>
    /// Initializes a new instance of the <see cref="RemotePlayer"/> class.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="connection">The remote connection.</param>
    /// <param name="clientVersion">The expected client version of the connected player.</param>
    public RemotePlayer(IGameServerContext gameContext, IConnection connection, ClientVersion clientVersion)
        : base(gameContext)
    {
        this.Connection = connection;
        this._disconnectLog = new DisconnectLog(this, connection);
        this._clientVersion = clientVersion;
        this._ipAddress = connection.EndPoint is System.Net.IPEndPoint ipEndPoint
            ? (ipEndPoint.Address.IsIPv4MappedToIPv6 ? ipEndPoint.Address.MapToIPv4() : ipEndPoint.Address).ToString()
            : null;
        this.MainPacketHandler = new MainPacketHandlerPlugInContainer(this, gameContext.PlugInManager, gameContext.LoggerFactory);
        this.MainPacketHandler.Initialize();
        this.Connection!.PacketReceived += this.PacketReceivedAsync;
        this.Connection!.Disconnected += this.OnConnectionEndedAsync;
    }

    /// <inheritdoc />
    public event EventHandler? ClientVersionChanged;

    /// <inheritdoc />
    public string? IpAddress => this._ipAddress;

    /// <summary>
    /// Gets the game server context.
    /// </summary>
    public IGameServerContext GameServerContext => (IGameServerContext)this.GameContext;

    /// <inheritdoc />
    public ClientVersion ClientVersion
    {
        get
        {
            return this._clientVersion;
        }

        set
        {
            if (value == this.ClientVersion)
            {
                return;
            }

            this._clientVersion = value;
            this.ClientVersionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <inheritdoc />
    public override TimeSpan UnansweredFor => (this.Connection as IConnectionDiagnostics)?.UnansweredFor ?? TimeSpan.Zero;

    /// <summary>
    /// Gets the connection.
    /// </summary>
    internal IConnection? Connection { get; private set; }

    /// <summary>
    /// Gets the currently effective appearance serializer.
    /// </summary>
    internal IAppearanceSerializer AppearanceSerializer => this.ViewPlugIns.GetPlugIn<IAppearanceSerializer>() ?? throw new Exception("No appearance serializer available.");

    /// <summary>
    /// Gets the currently effective item serializer.
    /// </summary>
    internal IItemSerializer ItemSerializer => this.ViewPlugIns.GetPlugIn<IItemSerializer>() ?? throw new Exception("No item serializer available.");

    /// <summary>
    /// Gets the main packet handler.
    /// </summary>
    /// <value>
    /// The main packet handler.
    /// </value>
    internal MainPacketHandlerPlugInContainer MainPacketHandler { get; }

    /// <inheritdoc />
    protected override bool IsPlayerStoreOpeningAfterEnterSupported => this.ClientVersion.Season > 100;

    /// <inheritdoc />
    public override async ValueTask DisconnectUnreachableAsync(string cause)
    {
        this.DisconnectCause ??= cause;

        // Without the connection, nothing waits for the client anymore, neither a packet which is being handled nor
        // the messages which are sent while the player is removed from the game.
        await this.CloseConnectionAsync().ConfigureAwait(false);
        await this.StopHandlingPacketsAsync(MaximumWaitForPacket).ConfigureAwait(false);
        await this.DisconnectAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Stops handling packets of the client, and waits until the packet which is being handled is done.
    /// When the connection gets lost, that's always the case before the player is removed from the game, because the
    /// packets are handled one after another. When the player is removed for another reason, this has to be called
    /// before. Otherwise, a packet and the removal could change the player at the same time: e.g. an item which is
    /// just being dropped would be neither in the inventory nor on the ground.
    /// </summary>
    /// <param name="maximumWait">The maximum time to wait.</param>
    /// <returns>The task.</returns>
    internal async ValueTask StopHandlingPacketsAsync(TimeSpan maximumWait)
    {
        this._ignoresPackets = true;
        try
        {
            using var timeout = new CancellationTokenSource(maximumWait);
            using (await this._packetLock.LockAsync(timeout.Token).ConfigureAwait(false))
            {
                // Nothing to do; the following packets are ignored.
            }
        }
        catch (OperationCanceledException)
        {
            this.Logger.LogWarning("The player {Player} is still busy after {MaximumWait}.", this, maximumWait);
        }
    }

    /// <summary>
    /// Closes the connection to the client, but doesn't remove the player from the game yet. The caller has to do that
    /// with <see cref="Player.DisconnectAsync()"/> afterwards.
    /// </summary>
    /// <returns>The task.</returns>
    internal async ValueTask CloseConnectionAsync()
    {
        if (this.Connection is { } connection)
        {
            connection.Disconnected -= this.OnConnectionEndedAsync;
            this._disconnectLog.Write();
            await connection.DisconnectAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    protected override ICustomPlugInContainer<IViewPlugIn> CreateViewPlugInContainer()
    {
        return new ViewPlugInContainer(this, this.ClientVersion, this.GameContext.PlugInManager);
    }

    /// <inheritdoc/>
    protected override async ValueTask InternalDisconnectAsync()
    {
        this._disconnectLog.Write();
        await base.InternalDisconnectAsync().ConfigureAwait(false);
        if (this.Connection is { Connected: true })
        {
            await this.Connection.DisconnectAsync().ConfigureAwait(false);
            this.Connection.Dispose();
            this.Connection = null;
        }
    }

    /// <inheritdoc/>
    protected override async ValueTask DisposeAsyncCore()
    {
        // The teardown above only reaches the connection when the base teardown succeeded - a throw
        // out of it (which DisconnectAsync catches and continues from) would otherwise leave the
        // player disposed while its socket stays open with the packet handler still subscribed,
        // feeding client packets into the disposed player until the client gives up. And once the
        // player state advanced to Finished, the connection's own Disconnected -> DisconnectAsync
        // callback can no longer run the teardown either - so the disposal is the last place which
        // can still close it.
        if (this.Connection is { } connection)
        {
            this.Connection = null;
            connection.PacketReceived -= this.PacketReceivedAsync;
            connection.Disconnected -= this.OnConnectionEndedAsync;
            try
            {
                if (connection.Connected)
                {
                    await connection.DisconnectAsync().ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                this.Logger.LogError(ex, "Error while disconnecting the connection of player {Player} during disposal.", this);
            }
            finally
            {
                connection.Dispose();
            }
        }

        try
        {
            await base.DisposeAsyncCore().ConfigureAwait(false);
        }
        finally
        {
            // The packet handlers are subscribed to the server-wide plugin manager; without this, every
            // connection ever accepted stays reachable from it, even one which never logged in.
            this.MainPacketHandler.Dispose();
        }
    }

    /// <summary>
    /// Is getting called when a packet got received from the connection of the player.
    /// </summary>
    /// <param name="sequence">The packet.</param>
    private async ValueTask PacketReceivedAsync(ReadOnlySequence<byte> sequence)
    {
        using var loggingScope = this.Logger.BeginScope(
            ("GameServer", this.GameServerContext.Id),
            ("Connection", this.Connection!),
            ("Account", this.GetAccountName()),
            ("Character", this.GetSelectedCharacterName()));
        this._disconnectLog.Remember(this.GetAccountName(), this.GetSelectedCharacterName());

        Memory<byte> buffer = Memory<byte>.Empty;
        try
        {
            IMemoryOwner<byte>? owner = null;
            if (sequence.Length <= this._packetBuffer.Length)
            {
                sequence.CopyTo(this._packetBuffer);
                buffer = this._packetBuffer.AsMemory(0, this._packetBuffer.GetPacketSize());
            }
            else
            {
                owner = MemoryPool<byte>.Shared.Rent((int)sequence.Length);
                buffer = owner.Memory[..(int)sequence.Length];
                sequence.CopyTo(buffer.Span);
            }

            try
            {
                if (this.Logger.IsEnabled(LogLevel.Debug))
                {
                    this.Logger.LogDebug("[C->S] {0}", buffer.ToArray().AsString());
                }

                using (await this._packetLock.LockAsync().ConfigureAwait(false))
                {
                    if (!this._ignoresPackets)
                    {
                        await this.RunPersistenceExclusiveAsync(() => this.MainPacketHandler.HandlePacketAsync(this, buffer)).ConfigureAwait(false);
                    }
                }
            }
            finally
            {
                owner?.Dispose();
            }
        }
        catch (Exception ex)
        {
            this.Logger.LogError(ex, $"Error while processing the message: {buffer.ToArray().AsString()}");
        }
    }

    private ValueTask OnConnectionEndedAsync()
    {
        this._disconnectLog.Write();
        return this.DisconnectAsync();
    }

    private string GetAccountName()
    {
        var account = this.Account;
        if (account != null)
        {
            return account.LoginName;
        }

        return string.Empty;
    }

    private string GetSelectedCharacterName()
    {
        var character = this.SelectedCharacter;
        if (character != null)
        {
            return character.Name;
        }

        return string.Empty;
    }
}