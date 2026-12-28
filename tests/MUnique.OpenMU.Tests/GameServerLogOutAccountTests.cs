// <copyright file="GameServerLogOutAccountTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.Views.Login;
using MUnique.OpenMU.GameServer;

/// <summary>
/// Tests for <see cref="GameServer.LogOutAccountAsync"/>, with which players log their account out of the game on the website.
/// </summary>
[TestFixture]
public class GameServerLogOutAccountTests
{
    private const string LoginName = "player";

    private GameServer _gameServer = null!;

    /// <summary>Creates the game server.</summary>
    [SetUp]
    public void SetUp() => this._gameServer = TestGameServers.Create(TestGameServers.CreateStartableConfiguration());

    /// <summary>Disposes the game server, which stops its timers.</summary>
    /// <returns>The task.</returns>
    [TearDown]
    public async Task TearDownAsync() => await this._gameServer.DisposeAsync().ConfigureAwait(false);

    /// <summary>
    /// The client is sent to its login screen while the player is still connected: without that message, or when it
    /// comes too late, the client takes the disconnect for a lost connection and logs in again by itself.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ClientGoesToLoginScreenBeforeDisconnectAsync()
    {
        var player = await this.AddPlayerAsync(LoginName).ConfigureAwait(false);
        var other = await this.AddPlayerAsync("player2").ConfigureAwait(false);
        State? stateAtMessage = null;
        var logout = Mock.Get(player.ViewPlugIns.GetPlugIn<ILogoutPlugIn>()!);
        logout.Setup(p => p.LogoutAsync(LogoutType.BackToServerSelection))
            .Callback(() => stateAtMessage = player.PlayerState.CurrentState)
            .Returns(ValueTask.CompletedTask);

        var isLoggedOut = await this._gameServer.LogOutAccountAsync(LoginName).ConfigureAwait(false);

        Assert.That(isLoggedOut, Is.True);
        Assert.That(stateAtMessage, Is.EqualTo(PlayerState.Authenticated));
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
        Assert.That(other.PlayerState.CurrentState, Is.EqualTo(PlayerState.Authenticated), "Only the own account is logged out.");
        Assert.That(await this._gameServer.Context.GetPlayersAsync().ConfigureAwait(false), Is.EquivalentTo(new[] { other }));
    }

    /// <summary>An offline session, i.e. offline leveling or an offline store, ends.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OfflineSessionEndsAsync()
    {
        var offlinePlayer = new OfflinePlayer(this._gameServer.Context);
        await this._gameServer.Context.AddPlayerAsync(offlinePlayer).ConfigureAwait(false);
        Assert.That(this._gameServer.Context.OfflinePlayerManager.TryAdd(LoginName, offlinePlayer), Is.True);

        Assert.That(await this._gameServer.LogOutAccountAsync(LoginName).ConfigureAwait(false), Is.True);

        Assert.That(this._gameServer.Context.OfflinePlayerManager.IsActive(LoginName), Is.False);
        Assert.That(await this._gameServer.Context.GetPlayersAsync().ConfigureAwait(false), Is.Empty);
    }

    /// <summary>An account which isn't on the game server isn't reported as logged out.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task UnknownAccountAsync()
    {
        var player = await this.AddPlayerAsync("player2").ConfigureAwait(false);

        Assert.That(await this._gameServer.LogOutAccountAsync(LoginName).ConfigureAwait(false), Is.False);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.Authenticated));
    }

    private async ValueTask<Player> AddPlayerAsync(string loginName)
    {
        var player = new LoginTestPlayer(this._gameServer.Context) { Account = new Persistence.BasicModel.Account { LoginName = loginName } };
        await this._gameServer.Context.AddPlayerAsync(player).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.Authenticated).ConfigureAwait(false);
        return player;
    }
}
