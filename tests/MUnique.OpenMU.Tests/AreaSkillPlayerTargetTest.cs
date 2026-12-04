// <copyright file="AreaSkillPlayerTargetTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Skills;
using MUnique.OpenMU.GameLogic.Views;

/// <summary>
/// Tests the target id handling of area skills (<see cref="AreaSkillTargetSelector.IsOwnId"/>).
/// Which players get hurt is tested in <see cref="AreaSkillPvpIntegrationTest"/>.
/// </summary>
[TestFixture]
internal class AreaSkillPlayerTargetTest
{
    private Player _attacker = null!;
    private Player _target = null!;

    /// <summary>
    /// Sets up two players in one game context.
    /// </summary>
    [SetUp]
    public async ValueTask SetUpAsync()
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        this._attacker = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        this._target = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
    }

    /// <summary>
    /// Tests that the own id is recognized, which a former client version sent instead of "no target".
    /// </summary>
    [Test]
    public void OwnIdIsRecognized()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AreaSkillTargetSelector.IsOwnId(this._attacker, ViewExtensions.ConstantPlayerId), Is.True, "constant id");
            Assert.That(AreaSkillTargetSelector.IsOwnId(this._attacker, this._attacker.Id), Is.True, "own id");
            Assert.That(AreaSkillTargetSelector.IsOwnId(this._attacker, AreaSkillTargetSelector.UndefinedTarget), Is.False, "no target");
            Assert.That(AreaSkillTargetSelector.IsOwnId(this._attacker, this._target.Id), Is.False, "other player");
        });
    }
}
