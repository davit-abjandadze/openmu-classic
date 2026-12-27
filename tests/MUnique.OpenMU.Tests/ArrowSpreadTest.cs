// <copyright file="ArrowSpreadTest.cs" company="MUnique">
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
/// Casts the arrow skills of the Elf at monsters which stand close together, like in the Devil Square and the Blood Castle,
/// through <see cref="AreaSkillAttackAction"/>, and checks how the arrows spread over them.
/// </summary>
[TestFixture]
public class ArrowSpreadTest
{
    private const short TripleShotNumber = 24;
    private const short MultiShotNumber = 235;
    private const short HydraNumber = 49;
    private const byte MuseElfNumber = 10;

    private static readonly Point ElfPosition = new(50, 127);

    private GameConfiguration _configuration = null!;
    private IGameContext _gameContext = null!;
    private GameMap _lorencia = null!;
    private Player? _elf;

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

        foreach (var settings in this._configuration.Skills.Where(s => s.Number is TripleShotNumber or MultiShotNumber).Select(s => s.AreaSkillSettings!))
        {
            // Without the delays, each cast hits before it returns.
            settings.DelayPerOneDistance = TimeSpan.Zero;
            settings.DelayBetweenHits = TimeSpan.Zero;
        }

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
    /// Tests that each arrow hits another monster, if enough monsters stand in front of the Elf.
    /// </summary>
    /// <param name="skillNumber">The number of the skill.</param>
    /// <param name="expected">The expected number of hit monsters.</param>
    /// <returns>The task.</returns>
    [TestCase(TripleShotNumber, 3)]
    [TestCase(MultiShotNumber, 5)]
    public async Task ArrowsHitDifferentMonstersAsync(short skillNumber, int expected)
    {
        var losses = await this.CastAsync(skillNumber, (1, 0), (1, -1), (1, 1), (2, -1), (2, 0), (2, 1), (3, 0)).ConfigureAwait(false);

        Assert.That(losses.Count(l => l > 0), Is.EqualTo(expected));
        Assert.That(losses[0], Is.GreaterThan(0), "the locked monster is hit");
    }

    /// <summary>
    /// Tests that the locked monster is always hit, wherever it stands in the crowd.
    /// </summary>
    /// <param name="skillNumber">The number of the skill.</param>
    /// <returns>The task.</returns>
    [Test]
    public async Task LockedMonsterIsHitAsync([Values(TripleShotNumber, MultiShotNumber)] short skillNumber)
    {
        (int X, int Y)[] crowd = [(1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1), (2, 0), (2, 1), (2, 2), (0, 2), (-2, 1), (3, 1), (-3, -2)];
        foreach (var locked in crowd)
        {
            var losses = await this.CastAsync(skillNumber, [locked, .. crowd.Except([locked])]).ConfigureAwait(false);
            Assert.That(losses[0], Is.GreaterThan(0), $"locked monster at {locked}");
        }
    }

    /// <summary>
    /// Tests that all arrows still hit a monster which stands alone in front of the Elf.
    /// </summary>
    /// <remarks>The damage of an arrow varies, so many casts are compared with the ones whose arrows hit different monsters.</remarks>
    /// <param name="skillNumber">The number of the skill.</param>
    /// <param name="arrows">The number of arrows.</param>
    /// <returns>The task.</returns>
    [TestCase(TripleShotNumber, 3)]
    [TestCase(MultiShotNumber, 5)]
    public async Task AllArrowsHitSingleMonsterAsync(short skillNumber, int arrows)
    {
        const int casts = 300;
        double alone = 0;
        double crowd = 0;
        for (var i = 0; i < casts; i++)
        {
            alone += (await this.CastAsync(skillNumber, (1, 0)).ConfigureAwait(false))[0];
            crowd += (await this.CastAsync(skillNumber, (1, 0), (1, -1), (1, 1), (2, -1), (2, 0), (2, 1), (3, 0)).ConfigureAwait(false))[0];
        }

        Assert.That(alone / crowd, Is.EqualTo(arrows).Within(5).Percent);
    }

    /// <summary>
    /// Tests that the arrows don't spread to the monsters beside a boss.
    /// </summary>
    /// <param name="skillNumber">The number of the skill.</param>
    /// <returns>The task.</returns>
    [Test]
    public async Task ArrowsStayOnBossAsync([Values(TripleShotNumber, MultiShotNumber)] short skillNumber)
    {
        var configuration = new BossResetDamageConfiguration { MaxDamage = 0, FurtherArrowFactor = 1 };
        configuration.Bosses.Add(new BossResetDamageBoss { MonsterNumber = HydraNumber });
        var plugIn = this._gameContext.FeaturePlugIns.GetPlugIn<BossResetDamagePlugIn>()!;
        var previous = plugIn.Configuration;
        plugIn.Configuration = configuration;
        try
        {
            var losses = await this.CastAsync(skillNumber, (1, 0), (2, -1), (2, 0), (2, 1), (3, 0)).ConfigureAwait(false);
            Assert.That(losses[0], Is.GreaterThan(0));
            Assert.That(losses.Skip(1), Is.All.Zero);
        }
        finally
        {
            plugIn.Configuration = previous;
        }
    }

    private static void Restore(Player player)
    {
        var attributes = player.Attributes!;
        attributes[Stats.CurrentHealth] = attributes[Stats.MaximumHealth];
        attributes[Stats.CurrentMana] = attributes[Stats.MaximumMana];
        attributes[Stats.CurrentAbility] = attributes[Stats.MaximumAbility];
    }

    /// <summary>
    /// Casts the skill once at the first of the monsters at the offsets from the Elf.
    /// </summary>
    /// <returns>The lost health of each monster.</returns>
    private async ValueTask<List<int>> CastAsync(short skillNumber, params (int X, int Y)[] offsets)
    {
        var elf = this._elf ??= await this.CreateElfAsync().ConfigureAwait(false);
        var monsters = new List<Monster>();
        foreach (var (x, y) in offsets)
        {
            monsters.Add(await this.CreateMonsterAsync(new Point((byte)(ElfPosition.X + x), (byte)(ElfPosition.Y + y))).ConfigureAwait(false));
        }

        Restore(elf);
        var before = monsters.Select(m => m.Health).ToList();
        await new AreaSkillAttackAction().AttackAsync(elf, monsters[0].Id, (ushort)skillNumber, monsters[0].Position, 0).ConfigureAwait(false);
        var losses = monsters.Select((m, i) => before[i] - m.Health).ToList();
        foreach (var monster in monsters)
        {
            await this._lorencia.RemoveAsync(monster).ConfigureAwait(false);
        }

        return losses;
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
        attributes.AddElement(new ConstantElement(1_000_000_000), Stats.AttackRatePvm); // no arrow misses
        attributes.AddElement(new ConstantElement(5_000), Stats.MinimumPhysBaseDmg);
        attributes.AddElement(new ConstantElement(5_000), Stats.MaximumPhysBaseDmg);
        foreach (var number in new[] { TripleShotNumber, MultiShotNumber })
        {
            await player.SkillList!.AddLearnedSkillAsync(this._configuration.Skills.Single(s => s.Number == number)).ConfigureAwait(false);
        }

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

    private async ValueTask<Monster> CreateMonsterAsync(Point position)
    {
        var definition = this._configuration.Monsters.Single(m => m.Number == HydraNumber);
        var spawnArea = new MonsterSpawnArea
        {
            MonsterDefinition = definition,
            GameMap = this._lorencia.Definition,
            X1 = position.X,
            Y1 = position.Y,
            X2 = position.X,
            Y2 = position.Y,
            Quantity = 1,
            SpawnTrigger = SpawnTrigger.Automatic,
            MaximumHealthOverride = 100_000_000,
        };
        var monster = new Monster(spawnArea, definition, this._lorencia, NullDropGenerator.Instance, new Mock<INpcIntelligence>().Object, this._gameContext.PlugInManager, this._gameContext.PathFinderPool);
        monster.Initialize();
        await this._lorencia.AddAsync(monster).ConfigureAwait(false);
        return monster;
    }
}
