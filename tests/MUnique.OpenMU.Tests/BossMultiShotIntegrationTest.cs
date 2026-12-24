// <copyright file="BossMultiShotIntegrationTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlayerActions.Skills;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Casts the real Multi-Shot of the classic data at a boss, through <see cref="AreaSkillAttackAction"/>, and checks that
/// all arrows of one cast together deal at most the maximum damage of the <see cref="BossResetDamagePlugIn"/>.
/// Also casts the real Poison, whose damage over time has its own limit.
/// </summary>
[TestFixture]
public class BossMultiShotIntegrationTest
{
    private const short MultiShotNumber = 235;
    private const short PoisonNumber = 1;
    private const short HydraNumber = 49;
    private const byte MuseElfNumber = 10;
    private const int Casts = 12;

    private static readonly Point ElfPosition = new(50, 127);
    private static readonly Point BossPosition = new(51, 127);

    private GameConfiguration _configuration = null!;
    private IGameContext _gameContext = null!;
    private GameMap _lorencia = null!;

    /// <summary>
    /// Creates the classic data and a game context with its plugin configuration.
    /// </summary>
    /// <returns>The task.</returns>
    [OneTimeSetUp]
    public async Task CreateGameAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        await new ClassicDataInitialization(contextProvider, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);
        using var context = contextProvider.CreateNewContext();
        this._configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).Single();

        var mapInitializer = new MapInitializer(this._configuration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var plugInManager = new PlugInManager(this._configuration.PlugInConfigurations, NullLoggerFactory.Instance, null, null);
        plugInManager.DeactivatePlugIn<OlympiadPlugIn>(); // Its files are shared by all game contexts of the process.
        var gameContext = new GameContext(this._configuration, contextProvider, mapInitializer, NullLoggerFactory.Instance, plugInManager, NullDropGenerator.Instance, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;
        this._gameContext = gameContext;
        this._lorencia = (await gameContext.GetMapAsync(0).ConfigureAwait(false))!;
    }

    /// <summary>
    /// Tests that several arrows of one Multi-Shot hit the boss, but deal at most the maximum damage together,
    /// while one arrow alone stays below it.
    /// </summary>
    /// <remarks>
    /// The arrows land with a delay, which gets much longer when the machine is busy, so the damage of the casts is
    /// compared in total, after all arrows landed: it's at most casts x limit only if no cast deals more than the limit.
    /// Each part has its own boss, so that late arrows of the first part don't count for the second.
    /// </remarks>
    /// <returns>The task.</returns>
    [Test]
    public async Task MultiShotDealsAtMostTheLimitPerCastAsync()
    {
        var elf = await this.CreateElfAsync().ConfigureAwait(false);
        var multiShot = elf.SkillList!.GetSkill((ushort)MultiShotNumber)!;
        this.Configure(0);
        var boss = await this.CreateBossAsync().ConfigureAwait(false);
        var singleArrow = 0;
        for (var i = 0; i < 200; i++)
        {
            singleArrow = Math.Max(singleArrow, (int)(await elf.CalculateDamageAsync(boss, multiShot, false).ConfigureAwait(false)).HealthDamage);
        }

        var unlimited = await this.CastAsync(elf, boss).ConfigureAwait(false);

        var limit = singleArrow + 1;
        var plugIn = this.Configure(limit);
        boss = await this.CreateBossAsync().ConfigureAwait(false);
        var limited = await this.CastAsync(elf, boss).ConfigureAwait(false);
        var limitAfterCasts = this._gameContext.FeaturePlugIns.GetPlugIn<BossResetDamagePlugIn>() == plugIn ? plugIn.Configuration?.MaxDamage : null;

        Assert.Multiple(() =>
        {
            Assert.That(singleArrow, Is.GreaterThan(0), "precondition: an arrow hurts the boss");
            Assert.That(limitAfterCasts, Is.EqualTo(limit), "precondition: the configuration stayed");
            Assert.That(unlimited, Is.GreaterThan(Casts * limit), "precondition: several arrows of one cast hit the boss");
            Assert.That(limited, Is.LessThanOrEqualTo(Casts * limit), "the casts with the limit");
            Assert.That(limited, Is.GreaterThan(0), "the limited casts still hurt the boss");
        });
    }

    /// <summary>
    /// Tests that the arrows of one Multi-Shot after the first one deal the factor of their damage to the boss.
    /// </summary>
    /// <remarks>With the factor 0 only the first arrow counts, so the factor 0.4 is 40% of the way to the full damage.</remarks>
    /// <returns>The task.</returns>
    [Test]
    public async Task FurtherArrowsOfMultiShotDealLessAsync()
    {
        var elf = await this.CreateElfAsync().ConfigureAwait(false);
        var damages = new List<double>();
        foreach (var factor in new[] { 0f, 0.4f, 1f })
        {
            this.Configure(0, factor);
            damages.Add(await this.CastAsync(elf, await this.CreateBossAsync().ConfigureAwait(false)).ConfigureAwait(false));
        }

        Assert.That(damages[2], Is.GreaterThan(damages[0] * 2), "precondition: several arrows of one cast hit the boss");
        Assert.That((damages[1] - damages[0]) / (damages[2] - damages[0]), Is.EqualTo(0.4).Within(0.1));
    }

    /// <summary>
    /// Tests that the Poison skill takes 3% of the health of the boss at once without a limit, and the limit with it.
    /// </summary>
    /// <param name="limit">The limit.</param>
    /// <param name="expected">The expected loss of health at once.</param>
    /// <returns>The task.</returns>
    [TestCase(0, 3_000_000)]
    [TestCase(1_000, 1_000)]
    public async Task PoisonSkillIsLimitedAsync(int limit, int expected)
    {
        var player = await this.CreateElfAsync().ConfigureAwait(false);
        await player.SkillList!.AddLearnedSkillAsync(this._configuration.Skills.Single(s => s.Number == PoisonNumber)).ConfigureAwait(false);
        var plugIn = this.Configure(9_000);
        plugIn.Configuration!.MaxPoisonDamage = limit;
        plugIn.Configuration = plugIn.Configuration;
        var boss = await this.CreateBossAsync().ConfigureAwait(false);
        var action = new TargetedSkillDefaultPlugin();
        for (var i = 0; i < 40 && boss.Attributes[Stats.IsPoisoned] < 1; i++)
        {
            Restore(player);
            await action.PerformSkillAsync(player, boss, (ushort)PoisonNumber).ConfigureAwait(false);
            await Task.Delay(500).ConfigureAwait(false);
        }

        Assert.That(boss.Attributes[Stats.IsPoisoned], Is.GreaterThan(0), "precondition: the boss is poisoned");

        // Nobody hits the boss anymore, so the next loss of health is the poison.
        var before = boss.Health;
        for (var i = 0; i < 400 && boss.Health == before; i++)
        {
            await Task.Delay(25).ConfigureAwait(false);
        }

        var loss = before - boss.Health;
        await this._lorencia.RemoveAsync(boss).ConfigureAwait(false);
        Assert.That(loss, Is.EqualTo(expected).Within(1).Percent);
    }

    /// <summary>
    /// Configures the active plugin with the Hydra as boss on every map and the maximum damage.
    /// </summary>
    /// <remarks>
    /// The configuration is set on the plugin itself, because whether the plugin gets the configuration of the classic
    /// data depends on the tests which ran before in the same process.
    /// </remarks>
    private BossResetDamagePlugIn Configure(int maxDamage, float furtherArrowFactor = 1)
    {
        var configuration = new BossResetDamageConfiguration { MaxDamage = maxDamage, FurtherArrowFactor = furtherArrowFactor };
        configuration.Bosses.Add(new BossResetDamageBoss { MonsterNumber = HydraNumber });
        var plugIn = this._gameContext.FeaturePlugIns.GetPlugIn<BossResetDamagePlugIn>()!;
        plugIn.Configuration = configuration;
        return plugIn;
    }

    private static void Restore(Player player)
    {
        var attributes = player.Attributes!;
        attributes[Stats.CurrentHealth] = attributes[Stats.MaximumHealth];
        attributes[Stats.CurrentMana] = attributes[Stats.MaximumMana];
        attributes[Stats.CurrentAbility] = attributes[Stats.MaximumAbility];
    }

    /// <summary>
    /// Casts Multi-Shot at the boss <see cref="Casts"/> times, then removes the boss from the map after its health
    /// stayed the same for a while.
    /// </summary>
    /// <returns>The damage of all casts.</returns>
    private async ValueTask<int> CastAsync(Player elf, Monster boss)
    {
        var action = new AreaSkillAttackAction();
        var before = boss.Health;
        for (var i = 0; i < Casts; i++)
        {
            Restore(elf);
            await action.AttackAsync(elf, boss.Id, (ushort)MultiShotNumber, boss.Position, 0).ConfigureAwait(false);
            await Task.Delay(300).ConfigureAwait(false);
        }

        var health = boss.Health;
        var unchanged = 0;
        for (var i = 0; i < 100 && unchanged < 10; i++)
        {
            await Task.Delay(200).ConfigureAwait(false);
            unchanged = boss.Health == health ? unchanged + 1 : 0;
            health = boss.Health;
        }

        await this._lorencia.RemoveAsync(boss).ConfigureAwait(false);
        return before - health;
    }

    private async ValueTask<Player> CreateElfAsync()
    {
        var characterClass = this._configuration.CharacterClasses.Single(c => c.Number == MuseElfNumber);
        var character = PlayerTestHelper.CreateCharacter(this._gameContext);
        character.CharacterClass = characterClass;
        character.Attributes.Clear();
        foreach (var attributeDefinition in characterClass.StatAttributes)
        {
            character.Attributes.Add(new StatAttribute(attributeDefinition.Attribute!, attributeDefinition.BaseValue));
        }

        character.CurrentMap = this._lorencia.Definition;
        character.PositionX = ElfPosition.X;
        character.PositionY = ElfPosition.Y;

        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext, character).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        var attributes = player.Attributes!;
        attributes[Stats.Level] = 400;
        attributes[Stats.BaseStrength] = 1000;
        attributes[Stats.BaseAgility] = 1000;
        attributes[Stats.BaseEnergy] = 1000;
        attributes[Stats.BaseVitality] = 1000;
        attributes.AddElement(new ConstantElement(10_000), Stats.AttackRatePvm);
        attributes.AddElement(new ConstantElement(5_000), Stats.MinimumPhysBaseDmg);
        attributes.AddElement(new ConstantElement(5_000), Stats.MaximumPhysBaseDmg);
        await player.SkillList!.AddLearnedSkillAsync(this._configuration.Skills.Single(s => s.Number == MultiShotNumber)).ConfigureAwait(false);

        player.Position = ElfPosition;
        if (player.CurrentMap != this._lorencia)
        {
            player.SetCurrentMapSilently(this._lorencia);
        }

        if (!this._lorencia.GetAttackablesInRange(ElfPosition, 0).Contains(player))
        {
            await this._lorencia.AddAsync(player).ConfigureAwait(false);
        }

        player.IsAlive = true;
        Restore(player);
        Assert.That(player.IsAtSafezone(), Is.False, "precondition: outside of the safezone");
        return player;
    }

    private async ValueTask<Monster> CreateBossAsync()
    {
        var definition = this._configuration.Monsters.Single(m => m.Number == HydraNumber);
        var spawnArea = new MonsterSpawnArea
        {
            MonsterDefinition = definition,
            GameMap = this._lorencia.Definition,
            X1 = BossPosition.X,
            Y1 = BossPosition.Y,
            X2 = BossPosition.X,
            Y2 = BossPosition.Y,
            Quantity = 1,
            SpawnTrigger = SpawnTrigger.Automatic,
            MaximumHealthOverride = 100_000_000,
        };
        var boss = new Monster(spawnArea, definition, this._lorencia, NullDropGenerator.Instance, new Mock<INpcIntelligence>().Object, this._gameContext.PlugInManager, this._gameContext.PathFinderPool);
        boss.Initialize();
        await this._lorencia.AddAsync(boss).ConfigureAwait(false);
        return boss;
    }
}
