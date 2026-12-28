// <copyright file="UnrequestedCharacterListPlugInTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Character;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Views.Character;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests for the <see cref="UnrequestedCharacterListPlugIn"/>.
/// </summary>
[TestFixture]
public class UnrequestedCharacterListPlugInTests
{
    private const string LoginName = "account";

    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(50);

    private GameServerContext _gameContext = null!;

    /// <summary>
    /// Sets up a game server context with the plugin.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        var persistence = LoginTestSetup.CreatePersistence(new Mock<IPlayerContext> { DefaultValue = DefaultValue.Mock }.Object);
        this._gameContext = LoginTestSetup.CreateGameServerContext(persistence, new Mock<ILoginServer>().Object);
        this._gameContext.PlugInManager.RegisterPlugInAtPlugInPoint<IPlayerStateChangedPlugIn>(new UnrequestedCharacterListPlugIn { WaitForRequest = Wait });
    }

    /// <summary>
    /// Disposes the game server context.
    /// </summary>
    /// <returns>The task.</returns>
    [TearDown]
    public async Task TearDownAsync()
    {
        await this._gameContext.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// A client which hangs in its automatic reconnect logs in again and again without requesting the list.
    /// It gets the list at its second login.
    /// </summary>
    [Test]
    public async ValueTask SendsListToHangingClientAtItsSecondLoginAsync()
    {
        var first = await this.LogInAsync().ConfigureAwait(false);
        await Task.Delay(Wait * 4).ConfigureAwait(false);
        Assert.That(ShownLists(first), Is.Zero, "the first login can't be told from a slow client");
        await first.DisconnectAsync().ConfigureAwait(false);

        var second = await this.LogInAsync().ConfigureAwait(false);
        await WaitForListAsync(second).ConfigureAwait(false);

        Assert.That(ShownLists(second), Is.EqualTo(1));
        Assert.That(second.PlayerState.CurrentState, Is.EqualTo(PlayerState.CharacterSelection));
    }

    /// <summary>
    /// The list isn't sent again when the client requests it after all.
    /// </summary>
    [Test]
    public async ValueTask SendsListOnlyOnceWhenRequestedLateAsync()
    {
        await (await this.LogInAsync().ConfigureAwait(false)).DisconnectAsync().ConfigureAwait(false);
        var player = await this.LogInAsync().ConfigureAwait(false);
        await WaitForListAsync(player).ConfigureAwait(false);

        await new RequestCharacterListAction().RequestCharacterListAsync(player).ConfigureAwait(false);

        Assert.That(ShownLists(player), Is.EqualTo(1));
    }

    /// <summary>
    /// A client which requests the list itself doesn't get another one, also when its login before was cut off.
    /// </summary>
    [Test]
    public async ValueTask SendsNothingToClientWhichRequestsAsync()
    {
        await (await this.LogInAsync().ConfigureAwait(false)).DisconnectAsync().ConfigureAwait(false);
        var player = await this.LogInAsync().ConfigureAwait(false);
        await new RequestCharacterListAction().RequestCharacterListAsync(player).ConfigureAwait(false);
        await Task.Delay(Wait * 4).ConfigureAwait(false);

        Assert.That(ShownLists(player), Is.EqualTo(1));
        await player.DisconnectAsync().ConfigureAwait(false);

        // The request also means that the next login starts from scratch.
        var next = await this.LogInAsync().ConfigureAwait(false);
        await Task.Delay(Wait * 4).ConfigureAwait(false);
        Assert.That(ShownLists(next), Is.Zero);
    }

    /// <summary>
    /// The login of another account isn't affected by a hanging client.
    /// </summary>
    [Test]
    public async ValueTask SendsNothingToOtherAccountAsync()
    {
        await (await this.LogInAsync().ConfigureAwait(false)).DisconnectAsync().ConfigureAwait(false);
        var other = await this.LogInAsync("other").ConfigureAwait(false);
        await Task.Delay(Wait * 4).ConfigureAwait(false);

        Assert.That(ShownLists(other), Is.Zero);
        Assert.That(other.PlayerState.CurrentState, Is.EqualTo(PlayerState.Authenticated));
    }

    private static int ShownLists(Player player)
        => Mock.Get(player.ViewPlugIns.GetPlugIn<IShowCharacterListPlugIn>()!).Invocations.Count;

    private static async ValueTask WaitForListAsync(Player player)
    {
        for (var i = 0; i < 100 && ShownLists(player) == 0; i++)
        {
            await Task.Delay(Wait).ConfigureAwait(false);
        }
    }

    private async ValueTask<Player> LogInAsync(string loginName = LoginName)
    {
        var player = new LoginTestPlayer(this._gameContext);
        await this._gameContext.AddPlayerAsync(player).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);

        // Like at the real login: the packet handler holds the persistence lock and the account is set after the state.
        await player.RunPersistenceExclusiveAsync(async () =>
        {
            await player.PlayerState.TryAdvanceToAsync(PlayerState.Authenticated).ConfigureAwait(false);
            await player.SetAccountAsync(new BasicModel.Account { LoginName = loginName }).ConfigureAwait(false);
        }).ConfigureAwait(false);
        return player;
    }
}
