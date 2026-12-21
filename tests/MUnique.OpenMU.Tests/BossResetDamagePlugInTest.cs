// <copyright file="BossResetDamagePlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests for the <see cref="BossResetDamagePlugIn"/>.
/// </summary>
[TestFixture]
public class BossResetDamagePlugInTest
{
    private const short HydraNumber = 49;

    /// <summary>
    /// Tests that the factor is the one of the nearest step outside of the steps, and linear between them.
    /// </summary>
    /// <param name="resets">The resets.</param>
    /// <param name="expected">The expected factor.</param>
    [TestCase(0, 1f)]
    [TestCase(1, 1f)]
    [TestCase(6, 0.75f)]
    [TestCase(11, 0.5f)]
    [TestCase(33, 0.3f)]
    [TestCase(55, 0.1f)]
    [TestCase(100, 0.1f)]
    public void FactorIsInterpolatedBetweenTheSteps(int resets, float expected)
    {
        var plugIn = CreatePlugIn(null, (55, 0.1f), (1, 1f), (11, 0.5f));

        Assert.That(plugIn.GetDamageFactor(resets), Is.EqualTo(expected).Within(0.0001f));
    }

    /// <summary>
    /// Tests that the damage isn't changed without steps.
    /// </summary>
    [Test]
    public void FactorIsOneWithoutSteps()
    {
        var plugIn = CreatePlugIn(null);

        Assert.That(plugIn.GetDamageFactor(55), Is.EqualTo(1f));
    }

    /// <summary>
    /// Tests that a boss with a map counts only on its map, and one without a map on every map.
    /// </summary>
    [Test]
    public void BossCountsOnItsMap()
    {
        var plugIn = new BossResetDamagePlugIn
        {
            Configuration = new BossResetDamageConfiguration
            {
                Bosses =
                {
                    new BossResetDamageBoss { MonsterNumber = HydraNumber, MapNumber = 7 },
                    new BossResetDamageBoss { MonsterNumber = 38 },
                },
            },
        };

        Assert.That(plugIn.IsBoss(HydraNumber, 7), Is.True);
        Assert.That(plugIn.IsBoss(HydraNumber, 9), Is.False, "the Hydra of the Devil Square");
        Assert.That(plugIn.IsBoss(38, 4), Is.True);
        Assert.That(plugIn.IsBoss(38, 0), Is.True);
        Assert.That(plugIn.IsBoss(77, 10), Is.False);
    }

    /// <summary>
    /// Tests that a player with resets deals the damage times the factor to a boss on its map.
    /// </summary>
    [Test]
    public async Task PlayerDealsLessDamageToTheBossAsync()
    {
        var (player, boss) = await CreateSetupAsync(bossMap: 0).ConfigureAwait(false);
        var before = await AverageHitAsync(player, boss).ConfigureAwait(false);

        player.GameContext.FeaturePlugIns.AddPlugIn(CreatePlugIn(0, (1, 1f), (55, 0.25f)), true);
        var after = await AverageHitAsync(player, boss).ConfigureAwait(false);

        Assert.That(BossResetDamagePlugIn.GetDamageFactor(player, boss), Is.EqualTo(0.25f));
        Assert.That(after / before, Is.EqualTo(0.25).Within(0.03));
    }

    /// <summary>
    /// Tests that the damage to the monster stays as it is on another map than the one of the boss.
    /// </summary>
    [Test]
    public async Task DamageStaysOnAnotherMapAsync()
    {
        var (player, boss) = await CreateSetupAsync(bossMap: 0).ConfigureAwait(false);
        player.GameContext.FeaturePlugIns.AddPlugIn(CreatePlugIn(1, (1, 1f), (55, 0.25f)), true);

        Assert.That(BossResetDamagePlugIn.GetDamageFactor(player, boss), Is.EqualTo(1f));
    }

    private static BossResetDamagePlugIn CreatePlugIn(short? mapNumber, params (int Resets, float Factor)[] steps)
    {
        var configuration = new BossResetDamageConfiguration();
        configuration.Bosses.Add(new BossResetDamageBoss { MonsterNumber = HydraNumber, MapNumber = mapNumber });
        foreach (var (resets, factor) in steps)
        {
            configuration.Steps.Add(new BossResetDamageStep { Resets = resets, DamageFactor = factor });
        }

        return new BossResetDamagePlugIn { Configuration = configuration };
    }

    private static async Task<double> AverageHitAsync(Player player, Monster boss)
    {
        double total = 0;
        var hits = 0;
        for (var i = 0; i < 400; i++)
        {
            var hit = await player.CalculateDamageAsync(boss, null, false).ConfigureAwait(false);
            if (hit.HealthDamage > 0)
            {
                total += hit.HealthDamage;
                hits++;
            }
        }

        Assert.That(hits, Is.GreaterThan(100));
        return total / hits;
    }

    private static async Task<(Player Player, Monster Boss)> CreateSetupAsync(short bossMap)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.Attributes![Stats.Resets] = 55;
        player.Attributes.AddElement(new ConstantElement(1000), Stats.AttackRatePvm);
        player.Attributes.AddElement(new ConstantElement(1000), Stats.MinimumPhysBaseDmg);
        player.Attributes.AddElement(new ConstantElement(1200), Stats.MaximumPhysBaseDmg);
        var map = (await player.GameContext.GetMapAsync((ushort)bossMap).ConfigureAwait(false))!;

        // A unique id, because the attributes of monster definitions are cached by their id.
        var definition = new BasicModel.MonsterDefinition { Id = Guid.NewGuid(), Number = HydraNumber, Designation = "Hydra" };
        var spawnArea = new MonsterSpawnArea
        {
            MonsterDefinition = definition,
            GameMap = map.Definition,
            X1 = 100,
            Y1 = 110,
            X2 = 100,
            Y2 = 110,
            Quantity = 1,
            SpawnTrigger = SpawnTrigger.Automatic,
            MaximumHealthOverride = 1_000_000,
        };
        var boss = new Monster(spawnArea, definition, map, NullDropGenerator.Instance, new Mock<INpcIntelligence>().Object, player.GameContext.PlugInManager, player.GameContext.PathFinderPool);
        boss.Initialize();
        return (player, boss);
    }
}
