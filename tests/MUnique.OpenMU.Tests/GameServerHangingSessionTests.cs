// <copyright file="GameServerHangingSessionTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Reflection;
using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;

/// <summary>
/// Tests for the disconnect of an account whose session hangs while it's removed from the game. Its account was
/// reported as logged out, but every login was refused until the restart of the server.
/// </summary>
[TestFixture]
public class GameServerHangingSessionTests
{
    private const string LoginName = "player";

    private GameServer _gameServer = null!;

    private Mock<ILoginServer> _loginServer = null!;

    /// <summary>Creates the game server.</summary>
    [SetUp]
    public void SetUp()
    {
        this._gameServer = TestGameServers.Create(TestGameServers.CreateStartableConfiguration());
        this._loginServer = Mock.Get(((IGameServerContext)this._gameServer.Context).LoginServer);
    }

    /// <summary>Disposes the game server, which stops its timers.</summary>
    /// <returns>The task.</returns>
    [TearDown]
    public async Task TearDownAsync() => await this._gameServer.DisposeAsync().ConfigureAwait(false);

    /// <summary>
    /// The account of a session which hangs is released for the next login. When the session goes on later, it neither
    /// saves its old state nor logs off the next session.
    /// </summary>
    /// <param name="isNewLogin">If set to <c>true</c>, the player logs in again, otherwise he uses the button on the website.</param>
    /// <returns>The task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task HangingSessionIsGivenUpAsync(bool isNewLogin)
    {
        var player = await this.AddPlayerAsync().ConfigureAwait(false);
        var goOn = new TaskCompletionSource();
        var hanging = player.RunPersistenceExclusiveAsync(async () => await goOn.Task.ConfigureAwait(false)).AsTask();

        var ending = isNewLogin ? this._gameServer.EndSessionForNewLoginAsync(LoginName) : this._gameServer.LogOutAccountAsync(LoginName);
        Assert.That(await ending.AsTask().WaitAsync(TimeSpan.FromSeconds(8)).ConfigureAwait(false), Is.True);

        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.Disconnected));
        Assert.That(await this._gameServer.Context.GetPlayersAsync().ConfigureAwait(false), Is.Empty);
        this._loginServer.Verify(s => s.LogOffAsync(LoginName, It.IsAny<byte>()), Times.Once);

        // The next session of the account.
        var nextPlayer = await this.AddPlayerAsync().ConfigureAwait(false);
        goOn.SetResult();
        await hanging.ConfigureAwait(false);
        await WaitUntilFinishedAsync(player).ConfigureAwait(false);

        Assert.That(await player.SaveProgressAsync().ConfigureAwait(false), Is.False, "The old state must not be saved anymore.");
        Assert.That(await nextPlayer.SaveProgressAsync().ConfigureAwait(false), Is.True);
        this._loginServer.Verify(s => s.LogOffAsync(LoginName, It.IsAny<byte>()), Times.Once, "The next session stays registered.");
        Assert.That(await this._gameServer.Context.GetPlayersAsync().ConfigureAwait(false), Is.EquivalentTo(new[] { nextPlayer }));
    }

    /// <summary>
    /// A session which is just being saved isn't given up, however long it takes: the next login would load the
    /// state from before. So the account isn't reported as logged out.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task SavingSessionIsNotGivenUpAsync()
    {
        var player = await this.AddPlayerAsync().ConfigureAwait(false);
        var goOn = new TaskCompletionSource<bool>();
        BlockingContext.Install(player, goOn.Task);

        Assert.That(await this._gameServer.LogOutAccountAsync(LoginName).AsTask().WaitAsync(TimeSpan.FromSeconds(8)).ConfigureAwait(false), Is.False);

        this._loginServer.Verify(s => s.LogOffAsync(LoginName, It.IsAny<byte>()), Times.Never);
        Assert.That(await this._gameServer.Context.GetPlayersAsync().ConfigureAwait(false), Is.EquivalentTo(new[] { player }));

        goOn.SetResult(true);
        await WaitUntilFinishedAsync(player).ConfigureAwait(false);
        this._loginServer.Verify(s => s.LogOffAsync(LoginName, It.IsAny<byte>()), Times.Once);
        Assert.That(await this._gameServer.Context.GetPlayersAsync().ConfigureAwait(false), Is.Empty);
    }

    private static async Task WaitUntilFinishedAsync(Player player)
    {
        for (var i = 0; i < 100 && player.PlayerState.CurrentState != PlayerState.Finished; i++)
        {
            await Task.Delay(20).ConfigureAwait(false);
        }

        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
    }

    private async ValueTask<Player> AddPlayerAsync()
    {
        var player = new LoginTestPlayer(this._gameServer.Context) { Account = new Persistence.BasicModel.Account { LoginName = LoginName } };
        player.SetLoginServerRegistration(LoginName);
        await this._gameServer.Context.AddPlayerAsync(player).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.Authenticated).ConfigureAwait(false);

        // That's what the game server does for a connected player.
        player.PlayerDisconnected += async disconnectedPlayer =>
        {
            if (disconnectedPlayer.ReleaseLoginServerRegistration() is { } loginName)
            {
                await this._loginServer.Object.LogOffAsync(loginName, 1).ConfigureAwait(false);
            }
        };
        return player;
    }

    /// <summary>
    /// A player context whose save waits, like the database context when the database is slow.
    /// </summary>
    public class BlockingContext : DispatchProxy
    {
        private IPlayerContext _inner = null!;

        private Task<bool> _save = null!;

        /// <summary>
        /// Replaces the persistence context of the player.
        /// </summary>
        /// <param name="player">The player.</param>
        /// <param name="save">The result of a save.</param>
        public static void Install(Player player, Task<bool> save)
        {
            var proxy = Create<IPlayerContext, BlockingContext>();
            var context = (BlockingContext)(object)proxy;
            context._inner = player.PersistenceContext;
            context._save = save;
            typeof(Player).GetField($"<{nameof(Player.PersistenceContext)}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(player, proxy);
        }

        /// <inheritdoc />
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            => targetMethod!.Name == nameof(IContext.SaveChangesAsync) ? new ValueTask<bool>(this._save) : targetMethod.Invoke(this._inner, args);
    }
}
