// <copyright file="DeadSessionLoginTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Threading;
using Moq;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.GameLogic.Views.Login;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;

/// <summary>
/// Tests for the login to an account whose other session is still there. When the connection of its client froze,
/// the login takes its place; a session whose client answers is protected.
/// </summary>
[TestFixture]
public class DeadSessionLoginTests
{
    private const string LoginName = "qa";

    private readonly HashSet<string> _reservations = new();
    private readonly List<string> _calls = new();

    private Mock<IEventPublisher> _eventPublisher = null!;
    private GameServerContext _gameServer = null!;
    private Mock<IPlayerContext> _playerContext = null!;

    /// <summary>
    /// Creates the game server.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._reservations.Clear();
        this._calls.Clear();
        var loginServer = new Mock<ILoginServer>();
        loginServer.Setup(l => l.TryLoginAsync(It.IsAny<string>(), It.IsAny<byte>()))
            .Returns((string name, byte _) => Task.FromResult(this._reservations.Add(name)));
        loginServer.Setup(l => l.LogOffAsync(It.IsAny<string>(), It.IsAny<byte>()))
            .Returns((string name, byte _) =>
            {
                this._calls.Add("log off");
                this._reservations.Remove(name);
                return ValueTask.CompletedTask;
            });
        this._eventPublisher = new Mock<IEventPublisher>();
        this._playerContext = new Mock<IPlayerContext> { DefaultValue = DefaultValue.Mock };
        this._playerContext.Setup(c => c.AuthenticateAsync(LoginName, "pw", It.IsAny<CancellationToken>())).ReturnsAsync(AccountState.Normal);
        this._playerContext.Setup(c => c.AuthenticateAsync(LoginName, "wrong", It.IsAny<CancellationToken>())).ReturnsAsync((AccountState?)null);
        this._playerContext.Setup(c => c.GetAccountByLoginNameAsync(LoginName, It.IsAny<CancellationToken>()))
            .Callback(() => this._calls.Add("load"))
            .ReturnsAsync(() => new Persistence.BasicModel.Account { LoginName = LoginName });
        this._gameServer = LoginTestSetup.CreateGameServerContext(LoginTestSetup.CreatePersistence(this._playerContext.Object), loginServer.Object, this._eventPublisher.Object);
    }

    /// <summary>
    /// Disposes the game server.
    /// </summary>
    /// <returns>The task.</returns>
    [TearDown]
    public async Task TearDownAsync() => await this._gameServer.DisposeAsync().ConfigureAwait(false);

    /// <summary>
    /// The client of the other session wasn't reachable for a while: it's ended, and only then the account is loaded,
    /// so that its last progress is in there.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task DeadSessionIsReplacedAsync()
    {
        var deadPlayer = await this.LoginAsync("pw").ConfigureAwait(false);
        deadPlayer.UnansweredTime = TimeSpan.FromSeconds(8);
        this._calls.Clear();

        var player = await this.LoginAsync("pw").ConfigureAwait(false);

        VerifyResult(player, LoginResult.Ok);
        Assert.That(player.Account?.LoginName, Is.EqualTo(LoginName));
        Assert.That(deadPlayer.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
        Assert.That(deadPlayer.DisconnectCause, Is.Not.Null);
        Assert.That(this._calls, Is.EqualTo(new[] { "log off", "load" }));
        Assert.That(this._reservations, Is.EquivalentTo(new[] { LoginName }));
        this._eventPublisher.Verify(e => e.PlayerAlreadyLoggedInAsync(It.IsAny<byte>(), It.IsAny<string>()), Times.Never);
    }

    /// <summary>
    /// A session whose client answers, or had just a short break, keeps the account.
    /// </summary>
    /// <param name="unansweredSeconds">The time for which the client didn't confirm anything.</param>
    /// <returns>The task.</returns>
    [TestCase(0)]
    [TestCase(7.9)]
    public async Task LiveSessionIsProtectedAsync(double unansweredSeconds)
    {
        var livePlayer = await this.LoginAsync("pw").ConfigureAwait(false);
        livePlayer.UnansweredTime = TimeSpan.FromSeconds(unansweredSeconds);

        var player = await this.LoginAsync("pw").ConfigureAwait(false);

        VerifyResult(player, LoginResult.AccountAlreadyConnected);
        Assert.That(livePlayer.PlayerState.CurrentState, Is.EqualTo(PlayerState.Authenticated));
        Assert.That(this._reservations, Is.EquivalentTo(new[] { LoginName }));
    }

    /// <summary>
    /// Nobody can end the session of an account without its password, also not a dead one.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task WrongPasswordEndsNothingAsync()
    {
        var deadPlayer = await this.LoginAsync("pw").ConfigureAwait(false);
        deadPlayer.UnansweredTime = TimeSpan.FromMinutes(1);

        var player = await this.LoginAsync("wrong").ConfigureAwait(false);

        VerifyResult(player, LoginResult.InvalidPassword);
        Assert.That(deadPlayer.PlayerState.CurrentState, Is.EqualTo(PlayerState.Authenticated));
    }

    /// <summary>
    /// When the dead session can't be ended in time, e.g. because the database is slow, the login is refused as before.
    /// Two sessions of an account at the same time would duplicate items.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task StuckDeadSessionKeepsTheAccountAsync()
    {
        var deadPlayer = await this.LoginAsync("pw").ConfigureAwait(false);
        deadPlayer.UnansweredTime = TimeSpan.FromMinutes(1);
        var isSaved = new TaskCompletionSource();
        deadPlayer.Saving = isSaved.Task;

        var player = await this.LoginAsync("pw").ConfigureAwait(false);

        VerifyResult(player, LoginResult.AccountAlreadyConnected);
        Assert.That(player.Account?.LoginName, Is.Not.EqualTo(LoginName));
        isSaved.SetResult();
    }

    /// <summary>
    /// A client which logs in again by itself every few seconds causes one warning, not one for each try.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task WarnsOnceAsync()
    {
        await this.LoginAsync("pw").ConfigureAwait(false);
        var action = new LoginAction();
        for (var i = 0; i < 5; i++)
        {
            await this.LoginAsync("pw", action).ConfigureAwait(false);
        }

        this._eventPublisher.Verify(e => e.PlayerAlreadyLoggedInAsync(It.IsAny<byte>(), LoginName), Times.Once);
    }

    /// <summary>
    /// The warning comes again after a minute, and each account has its own.
    /// </summary>
    [Test]
    public void WarningsPerAccountAndMinute()
    {
        var warnings = new LoginAttemptWarnings();
        var now = new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
        Assert.That(warnings.TryStart("a", now), Is.True);
        Assert.That(warnings.TryStart("A", now.AddSeconds(30)), Is.False);
        Assert.That(warnings.TryStart("b", now.AddSeconds(30)), Is.True);
        Assert.That(warnings.TryStart("a", now.AddSeconds(60)), Is.True);
        Assert.That(warnings.TryStart("b", now.AddSeconds(60)), Is.False);
    }

    private static void VerifyResult(Player player, LoginResult result)
    {
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowLoginResultPlugIn>()!)
            .Verify(p => p.ShowLoginResultAsync(result), Times.Once);
    }

    private async Task<TestSession> LoginAsync(string password, LoginAction? action = null)
    {
        var player = new TestSession(this._gameServer);
        await this._gameServer.AddPlayerAsync(player).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        player.PlayerDisconnected += async p =>
        {
            if (p.ReleaseLoginServerRegistration() is { } loginName)
            {
                await this._gameServer.LoginServer.LogOffAsync(loginName, this._gameServer.Id).ConfigureAwait(false);
            }
        };
        await (action ?? new LoginAction()).LoginAsync(player, LoginName, password).ConfigureAwait(false);
        return player;
    }

    private sealed class TestSession(IGameContext gameContext) : LoginTestPlayer(gameContext)
    {
        public TimeSpan UnansweredTime { get; set; }

        public Task Saving { get; set; } = Task.CompletedTask;

        public override TimeSpan UnansweredFor => this.UnansweredTime;

        protected override async ValueTask InternalDisconnectAsync()
        {
            await this.Saving.ConfigureAwait(false);
            await base.InternalDisconnectAsync().ConfigureAwait(false);
        }
    }
}
