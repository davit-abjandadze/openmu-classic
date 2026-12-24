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
        Assert.That(plugIn.GetDamage(20_000, 55), Is.EqualTo(20_000));
    }

    /// <summary>
    /// Tests that one hit deals at most the maximum damage, after the factor by the resets.
    /// </summary>
    [Test]
    public void HitIsLimited()
    {
        var plugIn = CreatePlugIn(null, 9_000);
        Assert.That(plugIn.GetDamage(23_000, 55), Is.EqualTo(9_000));
        Assert.That(plugIn.GetDamage(23_000, 0), Is.EqualTo(9_000));
        Assert.That(plugIn.GetDamage(5_000, 55), Is.EqualTo(5_000));
        Assert.That(plugIn.GetDamage(0, 55), Is.EqualTo(0));

        plugIn = CreatePlugIn(null, 9_000, (1, 1f), (55, 0.5f));
        Assert.That(plugIn.GetDamage(30_000, 55), Is.EqualTo(9_000));
        Assert.That(plugIn.GetDamage(10_000, 55), Is.EqualTo(5_000));
        Assert.That(plugIn.GetDamage(1, 55), Is.EqualTo(1), "at least 1");
    }

    /// <summary>
    /// Tests that the hits of one skill use on the same boss together deal at most the maximum damage.
    /// </summary>
    [Test]
    public void SkillUseDealsAtMostTheLimitPerBoss()
    {
        var skillUse = new BossSkillUse(9_000);
        Assert.That(skillUse.Take(1, 5_000), Is.EqualTo(5_000));
        Assert.That(skillUse.Take(1, 5_000), Is.EqualTo(4_000));
        Assert.That(skillUse.Take(1, 100), Is.EqualTo(0));
        Assert.That(skillUse.Take(2, 9_000), Is.EqualTo(9_000), "another boss");
    }

    /// <summary>
    /// Tests that the first hit of a skill use on each boss deals its full damage and the further ones the factor of it,
    /// within the maximum damage.
    /// </summary>
    [Test]
    public void FurtherHitsDealLess()
    {
        var skillUse = new BossSkillUse(9_000, 0.4f);
        Assert.That(skillUse.Take(1, 5_000), Is.EqualTo(5_000));
        Assert.That(skillUse.Take(1, 5_000), Is.EqualTo(2_000));
        Assert.That(skillUse.Take(1, 1), Is.EqualTo(1), "at least 1");
        Assert.That(skillUse.Take(1, 9_000), Is.EqualTo(1_999), "the rest of the limit");
        Assert.That(skillUse.Take(2, 5_000), Is.EqualTo(5_000), "another boss");

        skillUse = new BossSkillUse(0, 0.4f);
        Assert.That(skillUse.Take(1, 50_000), Is.EqualTo(50_000), "no limit");
        Assert.That(skillUse.Take(1, 50_000), Is.EqualTo(20_000), "no limit");
    }

    /// <summary>
    /// Tests that the hits which are calculated after entering a skill use count for it, also when they're calculated
    /// concurrently and later, and that the skill use ends with the method which entered it.
    /// </summary>
    [Test]
    public async Task HitsOfTheSkillUseCountTogetherAsync()
    {
        var (player, boss) = await CreateSetupAsync(bossMap: 0).ConfigureAwait(false);
        player.GameContext.FeaturePlugIns.AddPlugIn(CreatePlugIn(0, 1_500), true);

        var skillUse = BossResetDamagePlugIn.StartSkillUse(player);
        async Task<int> HitAsync()
        {
            BossResetDamagePlugIn.EnterSkillUse(skillUse);
            await Task.Yield();
            return (int)(await player.CalculateDamageAsync(boss, null, false).ConfigureAwait(false)).HealthDamage;
        }

        var hits = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(HitAsync))).ConfigureAwait(false);
        var after = await AverageHitAsync(player, boss).ConfigureAwait(false);

        Assert.That(skillUse, Is.Not.Null);
        Assert.That(hits.Sum(), Is.EqualTo(1_500));
        Assert.That(after, Is.GreaterThan(700), "hits outside of the skill use");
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

        Assert.That(BossResetDamagePlugIn.GetDamage(player, boss, 1_000), Is.EqualTo(250));
        Assert.That(after / before, Is.EqualTo(0.25).Within(0.03));
    }

    /// <summary>
    /// Tests that no hit of a player deals more than the maximum damage to a boss.
    /// </summary>
    [Test]
    public async Task PlayerHitsTheBossAtMostForTheLimitAsync()
    {
        var (player, boss) = await CreateSetupAsync(bossMap: 0).ConfigureAwait(false);
        player.GameContext.FeaturePlugIns.AddPlugIn(CreatePlugIn(0, 700), true);

        var hits = new List<int>();
        for (var i = 0; i < 200; i++)
        {
            var hit = await player.CalculateDamageAsync(boss, null, false).ConfigureAwait(false);
            if (hit.HealthDamage > 0)
            {
                hits.Add((int)hit.HealthDamage);
            }
        }

        Assert.That(hits, Is.Not.Empty);
        Assert.That(hits.Max(), Is.EqualTo(700));
    }

    /// <summary>
    /// Tests that a hit keeps the minimum share of its damage when the defense of the boss is higher than the damage,
    /// but only on the map of the boss, and that the share changes nothing when the defense is low.
    /// </summary>
    [Test]
    public async Task HitKeepsTheMinimumShareAsync()
    {
        var (player, boss) = await CreateSetupAsync(bossMap: 0).ConfigureAwait(false);
        var withoutDefense = await AverageHitAsync(player, boss).ConfigureAwait(false);
        var plugIn = CreatePlugIn(0);
        plugIn.Configuration!.MinimumDamageShare = 0.25f;
        plugIn.Configuration = plugIn.Configuration;
        player.GameContext.FeaturePlugIns.AddPlugIn(plugIn, true);
        var lowDefense = await AverageHitAsync(player, boss).ConfigureAwait(false);

        boss.Attributes.AddElement(new ConstantElement(5_000), Stats.DefensePvm);
        var highDefense = await AverageHitAsync(player, boss).ConfigureAwait(false);
        plugIn.Configuration = CreatePlugIn(1).Configuration;
        plugIn.Configuration!.MinimumDamageShare = 0.25f;
        plugIn.Configuration = plugIn.Configuration;
        var otherMap = await AverageHitAsync(player, boss).ConfigureAwait(false);

        Assert.That(lowDefense / withoutDefense, Is.EqualTo(1).Within(0.03));
        Assert.That(highDefense / withoutDefense, Is.EqualTo(0.25).Within(0.02));
        Assert.That(otherMap, Is.LessThan(withoutDefense * 0.1));
    }

    /// <summary>
    /// Tests that the poison of a player takes at most the limit from a boss, but the full damage without a limit or on another map.
    /// </summary>
    /// <param name="limit">The limit.</param>
    /// <param name="bossMap">The configured map of the boss, which is on map 0.</param>
    /// <param name="damage">The damage of the poison.</param>
    /// <param name="expected">The expected loss of health.</param>
    [TestCase(1_000, 0, 30_000, 1_000)]
    [TestCase(1_000, 0, 400, 400)]
    [TestCase(1_000, 1, 30_000, 30_000)]
    [TestCase(0, 0, 30_000, 30_000)]
    public async Task PoisonIsLimitedAsync(int limit, short bossMap, int damage, int expected)
    {
        var (player, boss) = await CreateSetupAsync(bossMap: 0).ConfigureAwait(false);
        var plugIn = CreatePlugIn(bossMap);
        plugIn.Configuration!.MaxPoisonDamage = limit;
        plugIn.Configuration = plugIn.Configuration;
        player.GameContext.FeaturePlugIns.AddPlugIn(plugIn, true);

        var before = boss.Health;
        await boss.ApplyPoisonDamageAsync(player, (uint)damage).ConfigureAwait(false);

        Assert.That(before - boss.Health, Is.EqualTo(expected));
    }

    /// <summary>
    /// Tests that the factor of the character class applies to its hits on the boss, but not to other classes, not above the maximum damage
    /// and not on another map.
    /// </summary>
    /// <param name="ownClass">If set to <c>true</c>, the factor is configured for the class of the player.</param>
    /// <param name="bossMap">The configured map of the boss, which is on map 0.</param>
    /// <param name="damage">The damage.</param>
    /// <param name="expected">The expected damage.</param>
    [TestCase(true, 0, 1_000, 1_800)]
    [TestCase(true, 0, 8_000, 9_000)]
    [TestCase(false, 0, 1_000, 1_000)]
    [TestCase(true, 1, 1_000, 1_000)]
    public async Task ClassFactorAppliesAsync(bool ownClass, short bossMap, int damage, int expected)
    {
        var (player, boss) = await CreateSetupAsync(bossMap: 0).ConfigureAwait(false);
        var classNumber = player.SelectedCharacter!.CharacterClass!.Number;
        var plugIn = CreatePlugIn(bossMap, 9_000);
        plugIn.Configuration!.ClassFactors.Add(new BossResetDamageClass { ClassNumber = (byte)(ownClass ? classNumber : classNumber + 1), DamageFactor = 1.8f });
        plugIn.Configuration = plugIn.Configuration;
        player.GameContext.FeaturePlugIns.AddPlugIn(plugIn, true);

        Assert.That(BossResetDamagePlugIn.GetDamage(player, boss, damage), Is.EqualTo(expected));
    }

    /// <summary>
    /// Tests that the damage to the monster stays as it is on another map than the one of the boss.
    /// </summary>
    [Test]
    public async Task DamageStaysOnAnotherMapAsync()
    {
        var (player, boss) = await CreateSetupAsync(bossMap: 0).ConfigureAwait(false);
        player.GameContext.FeaturePlugIns.AddPlugIn(CreatePlugIn(1, 700, (1, 1f), (55, 0.25f)), true);

        Assert.That(BossResetDamagePlugIn.GetDamage(player, boss, 1_000), Is.EqualTo(1_000));
    }

    private static BossResetDamagePlugIn CreatePlugIn(short? mapNumber, params (int Resets, float Factor)[] steps)
        => CreatePlugIn(mapNumber, 0, steps);

    private static BossResetDamagePlugIn CreatePlugIn(short? mapNumber, int maxDamage, params (int Resets, float Factor)[] steps)
    {
        var configuration = new BossResetDamageConfiguration { MaxDamage = maxDamage };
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
