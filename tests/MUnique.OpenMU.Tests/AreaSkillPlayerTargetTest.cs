// <copyright file="AreaSkillPlayerTargetTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Skills;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Tests which players an area skill may hit (<see cref="AreaSkillTargetSelector.CanAreaSkillHitPlayer"/>).
/// </summary>
[TestFixture]
internal class AreaSkillPlayerTargetTest
{
    private Player _attacker = null!;
    private Player _target = null!;

    /// <summary>
    /// Sets up two players in one game context, where area skills may hit players.
    /// </summary>
    [SetUp]
    public async ValueTask SetUpAsync()
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        gameContext.Configuration.AreaSkillHitsPlayer = true;
        this._attacker = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        this._target = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
    }

    /// <summary>
    /// Tests that a stranger is hit.
    /// </summary>
    [Test]
    public void StrangerIsHit()
    {
        Assert.That(AreaSkillTargetSelector.CanAreaSkillHitPlayer(this._attacker, this._target), Is.True);
    }

    /// <summary>
    /// Tests that no player is hit when the configuration doesn't allow it.
    /// </summary>
    [Test]
    public void NoPlayerIsHitWhenConfigurationIsOff()
    {
        this._attacker.GameContext.Configuration.AreaSkillHitsPlayer = false;

        Assert.That(AreaSkillTargetSelector.CanAreaSkillHitPlayer(this._attacker, this._target), Is.False);
    }

    /// <summary>
    /// Tests that a member of the own party is not hit.
    /// </summary>
    [Test]
    public void PartyMemberIsNotHit()
    {
        var party = new Party(new PartyManager(5, new NullLogger<Party>()), 5, new NullLogger<Party>());
        this._attacker.Party = party;
        this._target.Party = party;

        Assert.That(AreaSkillTargetSelector.CanAreaSkillHitPlayer(this._attacker, this._target), Is.False);
    }

    /// <summary>
    /// Tests that a member of the own guild is not hit, but a member of another guild is.
    /// </summary>
    [Test]
    public void GuildMemberIsNotHit()
    {
        this._attacker.GuildStatus = new GuildMemberStatus(1, GuildPosition.GuildMaster);
        this._target.GuildStatus = new GuildMemberStatus(1, GuildPosition.NormalMember);
        Assert.That(AreaSkillTargetSelector.CanAreaSkillHitPlayer(this._attacker, this._target), Is.False);

        this._target.GuildStatus = new GuildMemberStatus(2, GuildPosition.NormalMember);
        Assert.That(AreaSkillTargetSelector.CanAreaSkillHitPlayer(this._attacker, this._target), Is.True);
    }

    /// <summary>
    /// Tests that duelists hit each other, even in the same party or guild, but nobody else.
    /// </summary>
    [Test]
    public async Task DuelistsHitOnlyEachOtherAsync()
    {
        var bystander = await PlayerTestHelper.CreatePlayerAsync(this._attacker.GameContext).ConfigureAwait(false);
        this._attacker.GuildStatus = new GuildMemberStatus(1, GuildPosition.GuildMaster);
        this._target.GuildStatus = new GuildMemberStatus(1, GuildPosition.NormalMember);
        var duel = new DuelRoom(new DuelArea(), this._attacker, this._target) { State = DuelState.DuelStarted };
        this._attacker.DuelRoom = duel;
        this._target.DuelRoom = duel;

        Assert.Multiple(() =>
        {
            Assert.That(AreaSkillTargetSelector.CanAreaSkillHitPlayer(this._attacker, this._target), Is.True, "opponent");
            Assert.That(AreaSkillTargetSelector.CanAreaSkillHitPlayer(this._attacker, bystander), Is.False, "duelist hits bystander");
            Assert.That(AreaSkillTargetSelector.CanAreaSkillHitPlayer(bystander, this._attacker), Is.False, "bystander hits duelist");
        });
    }
}
