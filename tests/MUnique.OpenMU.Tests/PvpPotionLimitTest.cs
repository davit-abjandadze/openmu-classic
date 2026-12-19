// <copyright file="PvpPotionLimitTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlayerActions.ItemConsumeActions;
using MUnique.OpenMU.GameLogic.PvP;

/// <summary>
/// Tests the vitality limit of the healing potions in PvP, see <see cref="PvpClassBalanceConfiguration.PotionVitalityShare"/>.
/// </summary>
/// <remarks>
/// The test class has 35 health, plus 2 per level and 3 per point of vitality.
/// </remarks>
[TestFixture]
public class PvpPotionLimitTest
{
    private const float Share = 0.1f;

    private const int Level = 400;

    /// <summary>
    /// Tests that a potion recovers as if the vitality were the share of all stat points,
    /// while another player attacked the player within the limit duration.
    /// </summary>
    [Test]
    public async Task VitalityAboveTheShareRecoversLessInPvpAsync()
    {
        var player = await CreatePlayerAsync(vitality: 1000, Share).ConfigureAwait(false);
        player.LastAttackByPlayer = DateTime.UtcNow;

        var recovered = await RecoverAsync(player).ConfigureAwait(false);

        // 28 strength, 20 agility, 1000 vitality and 10 energy: the vitality counts as 105.8 of 1058 points.
        var maximumHealth = 35 + (2 * Level) + (3 * 1000);
        var limitedHealth = 35 + (2 * Level) + (3 * 105.8);
        Assert.That(player.Attributes![Stats.MaximumHealth], Is.EqualTo(maximumHealth));
        Assert.That(recovered, Is.EqualTo(maximumHealth * 0.3 * limitedHealth / maximumHealth).Within(1));
    }

    /// <summary>
    /// Tests that the potion recovers its full percentage when no player attacked the player within the limit duration.
    /// </summary>
    [Test]
    public async Task WithoutRecentAttackOfAPlayerRecoversFullyAsync()
    {
        var player = await CreatePlayerAsync(vitality: 1000, Share).ConfigureAwait(false);
        player.LastAttackByPlayer = DateTime.UtcNow - TimeSpan.FromSeconds(11);

        var recovered = await RecoverAsync(player).ConfigureAwait(false);

        Assert.That(recovered, Is.EqualTo(FullRecovery(player)).Within(1));
    }

    /// <summary>
    /// Tests that the potion recovers its full percentage when the vitality isn't above the share.
    /// </summary>
    [Test]
    public async Task VitalityWithinTheShareRecoversFullyAsync()
    {
        // 100 vitality of 1138 stat points.
        var player = await CreatePlayerAsync(vitality: 100, Share, strength: 1008).ConfigureAwait(false);
        player.LastAttackByPlayer = DateTime.UtcNow;

        var recovered = await RecoverAsync(player).ConfigureAwait(false);

        Assert.That(recovered, Is.EqualTo(FullRecovery(player)).Within(1));
    }

    /// <summary>
    /// Tests that a share of 0 switches the limit off.
    /// </summary>
    [Test]
    public async Task ShareOfZeroSwitchesTheLimitOffAsync()
    {
        var player = await CreatePlayerAsync(vitality: 1000, share: 0).ConfigureAwait(false);
        player.LastAttackByPlayer = DateTime.UtcNow;

        var recovered = await RecoverAsync(player).ConfigureAwait(false);

        Assert.That(recovered, Is.EqualTo(FullRecovery(player)).Within(1));
    }

    /// <summary>
    /// Tests that an attack of another player marks the time of the attack, which starts the limit.
    /// </summary>
    [Test]
    public async Task AttackOfAPlayerMarksTheTimeAsync()
    {
        var defender = await CreatePlayerAsync(vitality: 1000, Share).ConfigureAwait(false);
        var attacker = await PlayerTestHelper.CreatePlayerAsync(defender.GameContext).ConfigureAwait(false);
        var before = DateTime.UtcNow;

        await defender.AttackByAsync(attacker, null, false).ConfigureAwait(false);

        Assert.That(defender.LastAttackByPlayer, Is.GreaterThanOrEqualTo(before));
        Assert.That(attacker.LastAttackByPlayer, Is.EqualTo(DateTime.MinValue));
    }

    private static double FullRecovery(Player player) => player.Attributes![Stats.MaximumHealth] * 0.3;

    private static async Task<Player> CreatePlayerAsync(int vitality, float share, int strength = 28)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.Attributes![Stats.Level] = Level;
        player.Attributes[Stats.BaseStrength] = strength;
        player.Attributes[Stats.BaseVitality] = vitality;
        player.GameContext.FeaturePlugIns.AddPlugIn(new PvpClassBalancePlugIn { Configuration = new PvpClassBalanceConfiguration { PotionVitalityShare = share } }, true);
        return player;
    }

    /// <summary>
    /// Recovers the health of the empty player with a large healing potion (30 %) without recover steps, and returns the recovered health.
    /// </summary>
    private static async Task<double> RecoverAsync(Player player)
    {
        var handler = new LargeHealthPotionConsumeHandlerPlugIn();
        handler.Configuration = (RecoverConsumeHandlerConfiguration)handler.CreateDefaultConfig();
        handler.Configuration.RecoverSteps.Clear();
        var potion = new Item { Definition = new ItemDefinition { Group = 14, Number = 3, Width = 1, Height = 1, Durability = 255 }, Durability = 1 };
        player.Attributes![Stats.CurrentHealth] = 0;

        await handler.RecoverAsync(player, potion).ConfigureAwait(false);

        return player.Attributes[Stats.CurrentHealth];
    }
}
