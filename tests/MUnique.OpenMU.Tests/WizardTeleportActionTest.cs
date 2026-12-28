// <copyright file="WizardTeleportActionTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.Pathfinding;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests the cooldown and range checks of the <see cref="WizardTeleportAction"/>.
/// </summary>
[TestFixture]
public class WizardTeleportActionTest
{
    private const short TeleportSkillId = 6;
    private const short TeleportRange = 6;
    private const int ManaCost = 5;

    private static readonly Point Start = new(100, 100);

    /// <summary>
    /// Tests that a teleport which arrives a little before the cooldown ended is accepted: the client waits the
    /// whole cooldown, but the previous request may have been delayed more on its way to the server.
    /// </summary>
    /// <param name="remainingCooldownMs">The remaining cooldown on the server when the request arrives.</param>
    /// <param name="isAccepted">If set to <c>true</c>, the teleport is expected to be accepted.</param>
    [TestCase(300, true, TestName = "Arrives 300 ms early")]
    [TestCase(2000, false, TestName = "Arrives 2 s early")]
    public async ValueTask CooldownToleratesNetworkDelayAsync(int remainingCooldownMs, bool isAccepted)
    {
        var player = await CreatePlayerAsync().ConfigureAwait(false);
        player.TeleportCooldownUntil = DateTime.UtcNow.AddMilliseconds(remainingCooldownMs);

        await new WizardTeleportAction().TryTeleportWithSkillAsync(player, new Point((byte)(Start.X + 3), Start.Y)).ConfigureAwait(false);

        AssertTeleport(player, isAccepted);
    }

    /// <summary>
    /// Tests that an accepted teleport starts a cooldown of 2 seconds, the same as in the skill_eng.bmd of the client.
    /// </summary>
    [Test]
    public async ValueTask AcceptedTeleportStartsCooldownAsync()
    {
        var player = await CreatePlayerAsync().ConfigureAwait(false);

        var before = DateTime.UtcNow;
        await new WizardTeleportAction().TryTeleportWithSkillAsync(player, new Point((byte)(Start.X + 3), Start.Y)).ConfigureAwait(false);
        var after = DateTime.UtcNow;

        Assert.That(player.TeleportCooldownUntil, Is.InRange(before.AddSeconds(2), after.AddSeconds(2)));
    }

    /// <summary>
    /// Tests that a player who is still vanished in a teleport can't start the next one, even when the cooldown
    /// (minus its tolerance) is already over: it is hardly longer than the teleport itself.
    /// </summary>
    [Test]
    public async ValueTask RunningTeleportPreventsNextOneAsync()
    {
        var player = await CreatePlayerAsync().ConfigureAwait(false);
        player.IsTeleporting = true;

        await new WizardTeleportAction().TryTeleportWithSkillAsync(player, new Point((byte)(Start.X + 3), Start.Y)).ConfigureAwait(false);

        AssertTeleport(player, false);
    }

    /// <summary>
    /// Tests that a standing player can teleport exactly as far as the skill range, but not farther.
    /// </summary>
    /// <param name="distance">The distance of the target.</param>
    /// <param name="isAccepted">If set to <c>true</c>, the teleport is expected to be accepted.</param>
    [TestCase(TeleportRange, true, TestName = "Target at the skill range")]
    [TestCase(TeleportRange + 1, false, TestName = "Target beyond the skill range")]
    public async ValueTask StandingPlayerGetsNoExtraRangeAsync(int distance, bool isAccepted)
    {
        var player = await CreatePlayerAsync().ConfigureAwait(false);

        await new WizardTeleportAction().TryTeleportWithSkillAsync(player, new Point((byte)(Start.X + distance), Start.Y)).ConfigureAwait(false);

        AssertTeleport(player, isAccepted);
    }

    private static void AssertTeleport(Player player, bool isAccepted)
    {
        Assert.That(player.Attributes![Stats.CurrentMana], isAccepted ? Is.EqualTo(ManaCost) : Is.EqualTo(ManaCost * 2));
        Mock.Get(player.ViewPlugIns.GetPlugIn<ITeleportPlugIn>()!)
            .Verify(p => p.ShowTeleportedAsync(), isAccepted ? Times.Never() : Times.Once());
    }

    private static async ValueTask<Player> CreatePlayerAsync()
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        var mapDefinition = new BasicModel.GameMapDefinition { Number = 99, TerrainData = new byte[ushort.MaxValue + 3] };
        gameContext.Configuration.Maps.Add(mapDefinition);
        var map = new GameMap(mapDefinition, TimeSpan.FromMinutes(1), 8);

        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        player.Position = Start;
        player.SetCurrentMapSilently(map);

        var skill = new BasicModel.Skill { Number = TeleportSkillId, Range = TeleportRange };
        skill.ConsumeRequirements.Add(new BasicModel.AttributeRequirement { Attribute = Stats.CurrentMana, MinimumValue = ManaCost });
        await player.SkillList!.AddLearnedSkillAsync(skill).ConfigureAwait(false);
        player.Attributes![Stats.CurrentMana] = ManaCost * 2;
        return player;
    }
}
