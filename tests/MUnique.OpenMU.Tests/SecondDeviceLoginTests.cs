// <copyright file="SecondDeviceLoginTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Threading;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.GameLogic.Views.Login;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;

/// <summary>
/// Tests for the login to an account which is played on another device: a login which the player typed ends the other
/// session, a login which the client sends by itself never does.
/// </summary>
[TestFixture]
public class SecondDeviceLoginTests
{
    private const string LoginName = "qa";

    private static readonly LoginOrigin FirstDevice = new(true, Guid.NewGuid());
    private static readonly LoginOrigin SecondDevice = new(true, Guid.NewGuid());

    private readonly HashSet<string> _reservations = new();
    private readonly List<string> _calls = new();

    private Mock<IEventPublisher> _eventPublisher = null!;
    private Mock<IPlayerContext> _playerContext = null!;
    private GameServerContext _gameServer = null!;

    /// <summary>Creates the game server.</summary>
    [SetUp]
    public void SetUp()
    {
        this._reservations.Clear();
        this._calls.Clear();
        this._playerContext = new Mock<IPlayerContext> { DefaultValue = DefaultValue.Mock };
        this._playerContext.Setup(c => c.AuthenticateAsync(LoginName, "pw", It.IsAny<CancellationToken>())).ReturnsAsync(AccountState.Normal);
        this._playerContext.Setup(c => c.AuthenticateAsync(LoginName, "wrong", It.IsAny<CancellationToken>())).ReturnsAsync((AccountState?)null);
        this._playerContext.Setup(c => c.GetAccountByLoginNameAsync(LoginName, It.IsAny<CancellationToken>()))
            .Callback(() => this._calls.Add("load"))
            .ReturnsAsync(() => new Persistence.BasicModel.Account { LoginName = LoginName });
        this.CreateGameServer();
    }

    /// <summary>Disposes the game server.</summary>
    /// <returns>The task.</returns>
    [TearDown]
    public async Task TearDownAsync() => await this._gameServer.DisposeAsync().ConfigureAwait(false);

    /// <summary>
    /// The other session ends, and only then the account is loaded, so that its last progress is in there.
    /// The owner gets to know it. Clients which don't report the origin of their login can be replaced, too.
    /// </summary>
    /// <param name="isOldClient">If set to <c>true</c>, the client in the game doesn't report the origin of its login.</param>
    /// <returns>The task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task TypedLoginEndsOtherSessionAsync(bool isOldClient)
    {
        var first = await this.LoginAsync(isOldClient ? null : FirstDevice).ConfigureAwait(false);
        this._calls.Clear();

        var second = await this.LoginAsync(SecondDevice).ConfigureAwait(false);

        VerifyResult(second, LoginResult.Ok);
        Assert.That(second.Account?.LoginName, Is.EqualTo(LoginName));
        Assert.That(first.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
        Assert.That(this._calls, Is.EqualTo(new[] { "log off", "load" }));
        Assert.That(this._reservations, Is.EquivalentTo(new[] { LoginName }));
        this.VerifyTakenOverEvents(Times.Once());
        this._eventPublisher.Verify(e => e.PlayerAlreadyLoggedInAsync(It.IsAny<byte>(), It.IsAny<string>()), Times.Never);
    }

    /// <summary>The player can go back to the first device in the same way.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task PlayerCanGoBackToFirstDeviceAsync()
    {
        await this.LoginAsync(FirstDevice).ConfigureAwait(false);
        var second = await this.LoginAsync(SecondDevice).ConfigureAwait(false);

        var first = await this.LoginAsync(FirstDevice).ConfigureAwait(false);

        VerifyResult(first, LoginResult.Ok);
        Assert.That(second.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
    }

    /// <summary>
    /// The first device was offline for a while and logs in again by itself, but the player went on on the second one.
    /// It gets told not to try again, also while the connection of the second one is interrupted.
    /// </summary>
    /// <param name="unansweredSeconds">The time for which the client in the game didn't confirm anything.</param>
    /// <returns>The task.</returns>
    [TestCase(0)]
    [TestCase(60)]
    public async Task AutomaticLoginOfOtherDeviceIsRefusedAsync(double unansweredSeconds)
    {
        var second = await this.LoginAsync(SecondDevice).ConfigureAwait(false);
        second.UnansweredTime = TimeSpan.FromSeconds(unansweredSeconds);

        var first = await this.LoginAsync(FirstDevice with { IsTypedByPlayer = false }).ConfigureAwait(false);

        Mock.Get(first.ViewPlugIns.GetPlugIn<IShowAccountUsedElsewherePlugIn>()!).Verify(p => p.ShowLoginRefusedAsync(), Times.Once);
        Mock.Get(first.ViewPlugIns.GetPlugIn<IShowLoginResultPlugIn>()!).Verify(p => p.ShowLoginResultAsync(It.IsAny<LoginResult>()), Times.Never);
        Assert.That(second.PlayerState.CurrentState, Is.EqualTo(PlayerState.Authenticated));
        this.VerifyNothingEnded();
    }

    /// <summary>
    /// A client which lost its connection comes back as before: it's refused until its old session is dead.
    /// The same applies when the client in the game doesn't report its origin, because it could be the same one.
    /// </summary>
    /// <param name="isOldClient">If set to <c>true</c>, the client in the game doesn't report the origin of its login.</param>
    /// <returns>The task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task AutomaticLoginAfterLostConnectionAsync(bool isOldClient)
    {
        var lost = await this.LoginAsync(isOldClient ? null : FirstDevice).ConfigureAwait(false);
        var automatic = FirstDevice with { IsTypedByPlayer = false };

        VerifyResult(await this.LoginAsync(automatic).ConfigureAwait(false), LoginResult.AccountAlreadyConnected);
        Assert.That(lost.PlayerState.CurrentState, Is.EqualTo(PlayerState.Authenticated));

        lost.UnansweredTime = TimeSpan.FromSeconds(8);
        VerifyResult(await this.LoginAsync(automatic).ConfigureAwait(false), LoginResult.Ok);
        Assert.That(lost.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
        this.VerifyNothingEnded();
    }

    /// <summary>
    /// The player types the login again on the same device, e.g. after a lost connection. There is nothing to tell the owner.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task TypedLoginOnSameDeviceIsNotReportedAsync()
    {
        await this.LoginAsync(FirstDevice).ConfigureAwait(false);

        VerifyResult(await this.LoginAsync(FirstDevice).ConfigureAwait(false), LoginResult.Ok);

        this.VerifyTakenOverEvents(Times.Never());
    }

    /// <summary>Without the password, nobody can end a session.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task WrongPasswordEndsNothingAsync()
    {
        var first = await this.LoginAsync(FirstDevice).ConfigureAwait(false);

        VerifyResult(await this.LoginAsync(SecondDevice, "wrong").ConfigureAwait(false), LoginResult.InvalidPassword);

        Assert.That(first.PlayerState.CurrentState, Is.EqualTo(PlayerState.Authenticated));
        this.VerifyNothingEnded();
    }

    /// <summary>The login takes the place of the other session, so it also works when the game server is full.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task FullGameServerAsync()
    {
        await this._gameServer.DisposeAsync().ConfigureAwait(false);
        this.CreateGameServer(maximumPlayers: 1);
        var first = await this.LoginAsync(FirstDevice).ConfigureAwait(false);

        VerifyResult(await this.LoginAsync(SecondDevice).ConfigureAwait(false), LoginResult.Ok);

        Assert.That(first.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
    }

    /// <summary>
    /// The session on another game server goes on, when this one wouldn't accept the login anyway.
    /// </summary>
    /// <param name="isFull">If set to <c>true</c>, the game server is full. Otherwise, the account may not join it.</param>
    /// <returns>The task.</returns>
    [TestCase(true)]
    [TestCase(false)]
    public async Task RefusedLoginEndsNothingAsync(bool isFull)
    {
        await this._gameServer.DisposeAsync().ConfigureAwait(false);
        this.CreateGameServer(maximumPlayers: isFull ? (short)0 : (short)10, hasRequirement: !isFull);
        this._reservations.Add(LoginName);

        var second = await this.LoginAsync(SecondDevice).ConfigureAwait(false);

        VerifyResult(second, isFull ? LoginResult.ServerIsFull : LoginResult.NoChargeInfo);
        Assert.That(this._reservations, Is.EquivalentTo(new[] { LoginName }));
        this.VerifyNothingEnded();
    }

    /// <summary>
    /// When the account isn't released, e.g. because another login is in progress, the login is refused as before.
    /// Two sessions of an account at the same time would duplicate items.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OccupiedAccountIsRefusedAsync()
    {
        this._reservations.Add(LoginName);

        var second = await this.LoginAsync(SecondDevice).ConfigureAwait(false);

        VerifyResult(second, LoginResult.AccountAlreadyConnected);
        Assert.That(second.Account?.LoginName, Is.Not.EqualTo(LoginName));
        Assert.That(this._reservations, Is.EquivalentTo(new[] { LoginName }));
        this.VerifyTakenOverEvents(Times.Never());
    }

    private static void VerifyResult(Player player, LoginResult result)
    {
        var view = Mock.Get(player.ViewPlugIns.GetPlugIn<IShowLoginResultPlugIn>()!);
        view.Verify(p => p.ShowLoginResultAsync(result), Times.Once);
        view.Verify(p => p.ShowLoginResultAsync(It.IsAny<LoginResult>()), Times.Once);
    }

    private void VerifyNothingEnded()
    {
        this._eventPublisher.Verify(e => e.EndSessionForNewLoginAsync(It.IsAny<string>()), Times.Never);
        this.VerifyTakenOverEvents(Times.Never());
    }

    private void VerifyTakenOverEvents(Times times)
        => this._eventPublisher.Verify(e => e.GameEventAsync(It.Is<GameEvent>(g => g is AccountTakenOverEvent && ((AccountTakenOverEvent)g).LoginName == LoginName)), times);

    private void CreateGameServer(short maximumPlayers = 10, bool hasRequirement = false)
    {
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
        this._eventPublisher.Setup(e => e.EndSessionForNewLoginAsync(LoginName)).Returns(this.EndSessionAsync);
        var requirement = hasRequirement
            ? new Persistence.BasicModel.AttributeRequirement { Attribute = new AttributeDefinition(Guid.NewGuid(), "VIP", string.Empty), MinimumValue = 1 }
            : null;
        this._gameServer = LoginTestSetup.CreateGameServerContext(
            LoginTestSetup.CreatePersistence(this._playerContext.Object),
            loginServer.Object,
            this._eventPublisher.Object,
            maximumPlayers,
            joinRequirement: requirement);
    }

    private async ValueTask<bool> EndSessionAsync()
    {
        var players = await this._gameServer.GetPlayersAsync().ConfigureAwait(false);
        if (players.FirstOrDefault(p => p.Account?.LoginName == LoginName) is not { } player)
        {
            return false;
        }

        await player.DisconnectAsync().ConfigureAwait(false);
        return true;
    }

    private async Task<TestSession> LoginAsync(LoginOrigin? origin, string password = "pw")
    {
        var player = new TestSession(this._gameServer) { LoginOrigin = origin };
        await this._gameServer.AddPlayerAsync(player).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        player.PlayerDisconnected += async p =>
        {
            if (p.ReleaseLoginServerRegistration() is { } loginName)
            {
                await this._gameServer.LoginServer.LogOffAsync(loginName, this._gameServer.Id).ConfigureAwait(false);
            }
        };
        await new LoginAction().LoginAsync(player, LoginName, password).ConfigureAwait(false);
        return player;
    }

    private sealed class TestSession(IGameContext gameContext) : LoginTestPlayer(gameContext)
    {
        public TimeSpan UnansweredTime { get; set; }

        public override TimeSpan UnansweredFor => this.UnansweredTime;
    }
}
