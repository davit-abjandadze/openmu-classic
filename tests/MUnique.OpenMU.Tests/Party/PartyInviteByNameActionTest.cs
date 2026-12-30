// <copyright file="PartyInviteByNameActionTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Party;
using MUnique.OpenMU.GameLogic.Properties;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.Party;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Tests the <see cref="PartyInviteByNameAction"/>, which is behind the chat command '/party charname'.
/// </summary>
[TestFixture]
public class PartyInviteByNameActionTest
{
    private GameContext _gameContext = null!;
    private Player _inviter = null!;

    /// <summary>
    /// Creates the inviting player.
    /// </summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._gameContext = (GameContext)GameContextTestHelper.CreateGameContext();
        this._inviter = await this.CreatePlayerAsync("Inviter").ConfigureAwait(false);
    }

    /// <summary>
    /// Tests that a player is asked wherever he is, without regard to the case of the name, and joins when he accepts.
    /// </summary>
    [Test]
    public async Task DistantPlayerIsAskedAndJoinsAsync()
    {
        var invited = await this.CreatePlayerAsync("Friend").ConfigureAwait(false);
        this._inviter.Position = new(10, 10);
        invited.Position = new(200, 200);

        await new PartyInviteByNameAction().InviteAsync(this._inviter, "friend").ConfigureAwait(false);

        VerifyRequest(invited, this._inviter, Times.Once());
        VerifyMessage(this._inviter, nameof(PlayerMessage.RequestedPlayerForParty), "Friend");

        await new PartyResponseAction().HandleResponseAsync(invited, true).ConfigureAwait(false);

        Assert.That(this._inviter.Party, Is.Not.Null);
        Assert.That(invited.Party, Is.SameAs(this._inviter.Party));
        Assert.That(this._inviter.Party!.PartyMaster, Is.SameAs(this._inviter));
    }

    /// <summary>
    /// Tests the refusals which concern the name.
    /// </summary>
    /// <param name="name">The entered name.</param>
    /// <param name="messageKey">The key of the expected message.</param>
    [TestCase("Nobody", nameof(PlayerMessage.CharacterNotFound))]
    [TestCase("INVITER", nameof(PlayerMessage.CantInviteYourself))]
    [TestCase("", nameof(PlayerMessage.CharacterNameIsRequired))]
    public async Task WrongNameIsRefusedAsync(string name, string messageKey)
    {
        await new PartyInviteByNameAction().InviteAsync(this._inviter, name).ConfigureAwait(false);

        VerifyMessage(this._inviter, messageKey, name);
        Assert.That(this._inviter.LastPartyRequester, Is.Null);
    }

    /// <summary>
    /// Tests that nobody can be asked again and again: the open question blocks the potions of the asked player.
    /// </summary>
    [Test]
    public async Task SamePlayerIsNotAskedAgainAtOnceAsync()
    {
        var time = new ManualTimeProvider();
        var action = new PartyInviteByNameAction(time);
        var invited = await this.CreatePlayerAsync("Friend").ConfigureAwait(false);

        await action.InviteAsync(this._inviter, "Friend").ConfigureAwait(false);
        await new PartyResponseAction().HandleResponseAsync(invited, false).ConfigureAwait(false);
        time.Advance(PartyInviteByNameAction.SamePlayerInterval - TimeSpan.FromSeconds(1));
        await action.InviteAsync(this._inviter, "Friend").ConfigureAwait(false);
        VerifyRequest(invited, this._inviter, Times.Once());
        VerifyMessage(this._inviter, nameof(PlayerMessage.PartyInvitationTooEarly), "Friend");

        time.Advance(TimeSpan.FromSeconds(1));
        await action.InviteAsync(this._inviter, "Friend").ConfigureAwait(false);
        VerifyRequest(invited, this._inviter, Times.Exactly(2));
    }

    /// <summary>
    /// Tests that a party can be filled quickly, but not everybody can be asked at the same moment.
    /// </summary>
    [Test]
    public async Task NextPlayerIsAskedAfterShortTimeAsync()
    {
        var time = new ManualTimeProvider();
        var action = new PartyInviteByNameAction(time);
        await this.CreatePlayerAsync("First").ConfigureAwait(false);
        var second = await this.CreatePlayerAsync("Second").ConfigureAwait(false);

        await action.InviteAsync(this._inviter, "First").ConfigureAwait(false);
        await action.InviteAsync(this._inviter, "Second").ConfigureAwait(false);
        VerifyRequest(second, this._inviter, Times.Never());

        time.Advance(PartyInviteByNameAction.NextPlayerInterval);
        await action.InviteAsync(this._inviter, "Second").ConfigureAwait(false);
        VerifyRequest(second, this._inviter, Times.Once());
    }

    /// <summary>
    /// Tests that the rules of the request to a player nearby apply: only the master invites.
    /// </summary>
    [Test]
    public async Task PlainMemberCanNotInviteAsync()
    {
        var master = await this.CreatePlayerAsync("Master").ConfigureAwait(false);
        var invited = await this.CreatePlayerAsync("Friend").ConfigureAwait(false);
        await new PartyInviteByNameAction().InviteAsync(master, "Inviter").ConfigureAwait(false);
        await new PartyResponseAction().HandleResponseAsync(this._inviter, true).ConfigureAwait(false);

        await new PartyInviteByNameAction().InviteAsync(this._inviter, "Friend").ConfigureAwait(false);

        VerifyRequest(invited, this._inviter, Times.Never());
        VerifyMessage(this._inviter, nameof(PlayerMessage.YouAreNotPartyMaster));
    }

    private static void VerifyRequest(Player invited, Player inviter, Times times)
        => Mock.Get(invited.ViewPlugIns.GetPlugIn<IShowPartyRequestPlugIn>()!).Verify(v => v.ShowPartyRequestAsync(inviter), times);

    private static void VerifyMessage(Player player, string key, params object[] arguments)
    {
        var message = player.GetLocalizedMessage(key, arguments);
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!).Verify(v => v.ShowMessageAsync(message, MessageType.BlueNormal), Times.Once);
    }

    private async ValueTask<Player> CreatePlayerAsync(string name)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        player.SelectedCharacter!.Name = name;
        this._gameContext.PlayersByCharacterName[name] = player;
        return player;
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow = new(2026, 12, 30, 0, 0, 0, TimeSpan.Zero);

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => this._utcNow;

        /// <summary>
        /// Lets the time pass.
        /// </summary>
        /// <param name="time">The time.</param>
        public void Advance(TimeSpan time) => this._utcNow += time;
    }
}
