// <copyright file="PvpVitalityDamageTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PvP;

/// <summary>
/// Tests the additional damage which players with a lot of vitality take, see <see cref="PvpClassBalanceConfiguration.VitalityDamages"/>.
/// </summary>
/// <remarks>
/// The test class is of the class line 0, and has 35 health, plus 2 per level and 3 per point of vitality.
/// </remarks>
[TestFixture]
public class PvpVitalityDamageTest
{
    private const float Share = 0.1f;

    private const int Level = 400;

    /// <summary>
    /// Tests the factor of a player with 1000 vitality of 1058 stat points, of which the share allows 105.8.
    /// </summary>
    /// <param name="exponent">The exponent.</param>
    [TestCase(0f)]
    [TestCase(0.5f)]
    [TestCase(1f)]
    public async Task VitalityAboveTheShareTakesMoreDamageAsync(float exponent)
    {
        var (plugIn, player) = await CreateAsync(1000, Share, 0, exponent).ConfigureAwait(false);

        var health = 35 + (2 * Level) + (3 * 1000);
        var limitedHealth = 35 + (2 * Level) + (3 * 105.8);
        Assert.That(plugIn.GetVitalityDamageFactor(player), Is.EqualTo(Math.Pow(health / limitedHealth, exponent)).Within(0.001));
    }

    /// <summary>
    /// Tests that the damage stays the same with little vitality, for another class line, without a share and without a player.
    /// </summary>
    /// <param name="vitality">The vitality.</param>
    /// <param name="share">The share.</param>
    /// <param name="classLine">The configured class line.</param>
    [TestCase(6, Share, 0)]
    [TestCase(1000, Share, 4)]
    [TestCase(1000, 0f, 0)]
    public async Task OtherPlayersKeepTheirDamageAsync(int vitality, float share, byte classLine)
    {
        var (plugIn, player) = await CreateAsync(vitality, share, classLine, 1).ConfigureAwait(false);

        Assert.That(plugIn.GetVitalityDamageFactor(player), Is.EqualTo(1));
        Assert.That(plugIn.GetVitalityDamageFactor(null), Is.EqualTo(1));
    }

    /// <summary>
    /// Tests that the damage of a player includes the factor of the vitality of the defender, and not the one of the attacker.
    /// </summary>
    [Test]
    public async Task VitalityOfTheDefenderCountsAsync()
    {
        var (plugIn, defender) = await CreateAsync(1000, Share, 0, 1).ConfigureAwait(false);
        var attacker = await PlayerTestHelper.CreatePlayerAsync(defender.GameContext).ConfigureAwait(false);
        attacker.Attributes![Stats.BaseVitality] = 5;

        Assert.That(PvpClassBalancePlugIn.GetDamageFactor(attacker, DamageType.Physical, defender), Is.EqualTo(plugIn.GetVitalityDamageFactor(defender)).And.GreaterThan(2));
        Assert.That(PvpClassBalancePlugIn.GetDamageFactor(defender, DamageType.Physical, attacker), Is.EqualTo(1));
    }

    private static async Task<(PvpClassBalancePlugIn PlugIn, Player Player)> CreateAsync(int vitality, float share, byte classLine, float exponent)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.Attributes![Stats.Level] = Level;
        player.Attributes[Stats.BaseStrength] = 28;
        player.Attributes[Stats.BaseVitality] = vitality;
        var configuration = new PvpClassBalanceConfiguration { PotionVitalityShare = share };
        configuration.VitalityDamages.Add(new PvpVitalityDamage { CharacterClass = classLine, Exponent = exponent });
        var plugIn = new PvpClassBalancePlugIn { Configuration = configuration };
        player.GameContext.FeaturePlugIns.AddPlugIn(plugIn, true);
        return (plugIn, player);
    }
}
