// <copyright file="MonsterDamageByClassPlugInTest.cs" company="MUnique">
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
/// Tests for the <see cref="MonsterDamageByClassPlugIn"/>.
/// </summary>
[TestFixture]
public class MonsterDamageByClassPlugInTest
{
    private const short MonsterNumber = 304;

    /// <summary>
    /// Tests that only the hits of a listed class are changed, and that a hit deals at least 1 damage.
    /// </summary>
    /// <param name="ownClass">If set to <c>true</c>, the class of the player is listed; otherwise, another one.</param>
    /// <param name="factor">The factor.</param>
    /// <param name="damage">The damage of the hit.</param>
    /// <param name="expected">The expected damage.</param>
    [TestCase(true, 1.5f, 1_000, 1_500)]
    [TestCase(true, 1.5f, 1, 1)]
    [TestCase(true, 0.5f, 1, 1)]
    [TestCase(true, 1.5f, 0, 0)]
    [TestCase(false, 1.5f, 1_000, 1_000)]
    public async Task FactorAppliesToTheListedClassAsync(bool ownClass, float factor, int damage, int expected)
    {
        var (player, monster) = await CreateSetupAsync().ConfigureAwait(false);
        AddPlugIn(player, factor, ownClass);

        Assert.That(MonsterDamageByClassPlugIn.GetDamage(player, monster, damage), Is.EqualTo(expected));
    }

    /// <summary>
    /// Tests that the factor is the one of the nearest reset count outside of the configured ones, and changes evenly between them,
    /// and that the factors of another class don't matter.
    /// </summary>
    /// <param name="resets">The resets of the player.</param>
    /// <param name="expected">The expected damage of a hit with 10,000 damage.</param>
    [TestCase(0, 11_500)]
    [TestCase(1, 11_500)]
    [TestCase(3, 12_500)]
    [TestCase(5, 13_500)]
    [TestCase(8, 14_400)]
    [TestCase(10, 15_000)]
    [TestCase(55, 15_000)]
    public async Task FactorGrowsWithTheResetsAsync(int resets, int expected)
    {
        var (player, monster) = await CreateSetupAsync().ConfigureAwait(false);
        var classNumber = player.SelectedCharacter!.CharacterClass!.Number;
        player.Attributes![Stats.Resets] = resets;
        var configuration = new MonsterDamageByClassConfiguration
        {
            Classes =
            [
                new() { ClassNumber = classNumber, Resets = 10, DamageFactor = 1.5f },
                new() { ClassNumber = classNumber, Resets = 1, DamageFactor = 1.15f },
                new() { ClassNumber = classNumber, Resets = 5, DamageFactor = 1.35f },
                new() { ClassNumber = (byte)(classNumber + 1), Resets = 3, DamageFactor = 9 },
            ],
        };
        player.GameContext.FeaturePlugIns.AddPlugIn(new MonsterDamageByClassPlugIn { Configuration = configuration }, true);

        Assert.That(MonsterDamageByClassPlugIn.GetDamage(player, monster, 10_000), Is.EqualTo(expected).Within(2));
    }

    /// <summary>
    /// Tests that the damage stays as it is without the plugin.
    /// </summary>
    [Test]
    public async Task DamageStaysWithoutThePlugInAsync()
    {
        var (player, monster) = await CreateSetupAsync().ConfigureAwait(false);

        Assert.That(MonsterDamageByClassPlugIn.GetDamage(player, monster, 1_000), Is.EqualTo(1_000));
    }

    /// <summary>
    /// Tests that the calculated hits of a player on a monster are higher by the factor.
    /// </summary>
    [Test]
    public async Task HitsOnMonstersAreHigherAsync()
    {
        var (player, monster) = await CreateSetupAsync().ConfigureAwait(false);
        var before = await AverageHitAsync(player, monster).ConfigureAwait(false);
        AddPlugIn(player, 1.5f);
        var after = await AverageHitAsync(player, monster).ConfigureAwait(false);

        Assert.That(after / before, Is.EqualTo(1.5).Within(0.05));
    }

    /// <summary>
    /// Tests that the calculated hits on a boss of the <see cref="BossResetDamagePlugIn"/> stay as they are,
    /// but that the same monster is an ordinary one on another map.
    /// </summary>
    /// <param name="bossMap">The configured map of the boss, which is on map 0.</param>
    /// <param name="expected">The expected factor.</param>
    [TestCase(0, 1.0)]
    [TestCase(1, 1.5)]
    public async Task HitsOnBossesStayAsync(short bossMap, double expected)
    {
        var (player, monster) = await CreateSetupAsync().ConfigureAwait(false);
        var bosses = new BossResetDamageConfiguration();
        bosses.Bosses.Add(new BossResetDamageBoss { MonsterNumber = MonsterNumber, MapNumber = bossMap });
        player.GameContext.FeaturePlugIns.AddPlugIn(new BossResetDamagePlugIn { Configuration = bosses }, true);
        var before = await AverageHitAsync(player, monster).ConfigureAwait(false);
        AddPlugIn(player, 1.5f);
        var after = await AverageHitAsync(player, monster).ConfigureAwait(false);

        Assert.That(after / before, Is.EqualTo(expected).Within(0.05));
    }

    /// <summary>
    /// Tests that the calculated hits on another player stay as they are.
    /// </summary>
    [Test]
    public async Task HitsOnPlayersStayAsync()
    {
        var (player, _) = await CreateSetupAsync().ConfigureAwait(false);
        var opponent = await PlayerTestHelper.CreatePlayerAsync(player.GameContext).ConfigureAwait(false);
        var before = await AverageHitAsync(player, opponent).ConfigureAwait(false);
        AddPlugIn(player, 1.5f);
        var after = await AverageHitAsync(player, opponent).ConfigureAwait(false);

        Assert.That(MonsterDamageByClassPlugIn.GetDamage(player, opponent, 1_000), Is.EqualTo(1_000));
        Assert.That(after / before, Is.EqualTo(1).Within(0.05));
    }

    /// <summary>
    /// Tests that the damage to the summoned monster of another player stays as it is.
    /// </summary>
    [Test]
    public async Task DamageToSummonedMonstersStaysAsync()
    {
        var (player, _) = await CreateSetupAsync().ConfigureAwait(false);
        var owner = await PlayerTestHelper.CreatePlayerAsync(player.GameContext).ConfigureAwait(false);
        var summoned = await CreateMonsterAsync(player, new SummonedMonsterIntelligence(owner)).ConfigureAwait(false);
        AddPlugIn(player, 1.5f);

        Assert.That(summoned.SummonedBy, Is.SameAs(owner));
        Assert.That(MonsterDamageByClassPlugIn.GetDamage(player, summoned, 1_000), Is.EqualTo(1_000));
    }

    private static void AddPlugIn(Player player, float factor, bool ownClass = true)
    {
        var classNumber = player.SelectedCharacter!.CharacterClass!.Number;
        var configuration = new MonsterDamageByClassConfiguration();
        configuration.Classes.Add(new MonsterDamageByClassConfiguration.ClassDamageFactor { ClassNumber = (byte)(ownClass ? classNumber : classNumber + 1), DamageFactor = factor });
        player.GameContext.FeaturePlugIns.AddPlugIn(new MonsterDamageByClassPlugIn { Configuration = configuration }, true);
    }

    private static async Task<double> AverageHitAsync(Player player, IAttackable target)
    {
        double total = 0;
        var hits = 0;
        for (var i = 0; i < 1_000; i++)
        {
            var hit = await player.CalculateDamageAsync(target, null, false).ConfigureAwait(false);
            if (hit.HealthDamage + hit.ShieldDamage is > 0 and var damage)
            {
                total += damage;
                hits++;
            }
        }

        Assert.That(hits, Is.GreaterThan(30));
        return total / hits;
    }

    private static async Task<(Player Player, Monster Monster)> CreateSetupAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.Attributes!.AddElement(new ConstantElement(1000), Stats.AttackRatePvm);
        player.Attributes.AddElement(new ConstantElement(1000), Stats.AttackRatePvp);
        player.Attributes.AddElement(new ConstantElement(1000), Stats.MinimumPhysBaseDmg);
        player.Attributes.AddElement(new ConstantElement(1200), Stats.MaximumPhysBaseDmg);
        return (player, await CreateMonsterAsync(player, new Mock<INpcIntelligence>().Object).ConfigureAwait(false));
    }

    private static async Task<Monster> CreateMonsterAsync(Player player, INpcIntelligence intelligence)
    {
        var map = (await player.GameContext.GetMapAsync(0).ConfigureAwait(false))!;

        // A unique id, because the attributes of monster definitions are cached by their id.
        var definition = new BasicModel.MonsterDefinition { Id = Guid.NewGuid(), Number = MonsterNumber, Designation = "Witch Queen" };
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
        var monster = new Monster(spawnArea, definition, map, NullDropGenerator.Instance, intelligence, player.GameContext.PlugInManager, player.GameContext.PathFinderPool);
        monster.Initialize();
        return monster;
    }
}
