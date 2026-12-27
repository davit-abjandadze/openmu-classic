// <copyright file="DevilSquarePlayerProtectionTest.cs" company="MUnique">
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
using MUnique.OpenMU.GameLogic.Bots;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.Pet;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.GameLogic.PlayerActions.Skills;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests that players can't harm each other in the Devil Square, with the real skills of the classic data,
/// and that they still can in the other events, e.g. in the Blood Castle.
/// </summary>
[TestFixture]
public class DevilSquarePlayerProtectionTest
{
    private const short HellfireNumber = 10;
    private const short EnergyBallNumber = 17;
    private const short PoisonNumber = 1;
    private const byte DarkWizardNumber = 0;

    /// <summary>
    /// The number of attacks after which a hit is expected: a hit on a player may miss.
    /// </summary>
    private const int Casts = 30;

    private static readonly Point AttackerPosition = new(50, 127);
    private static readonly Point TargetPosition = new(51, 127);

    private readonly List<MiniGameContext> _games = [];

    private GameConfiguration _configuration = null!;
    private IGameContext _gameContext = null!;
    private MapInitializer _mapInitializer = null!;
    private GameMap _lorencia = null!;

    /// <summary>
    /// Creates the classic data and a game context with its plugin configuration, once for all tests.
    /// </summary>
    /// <returns>The task.</returns>
    [OneTimeSetUp]
    public async Task CreateGameAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        await new ClassicDataInitialization(contextProvider, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);
        using var context = contextProvider.CreateNewContext();
        this._configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).Single();

        this._mapInitializer = new MapInitializer(this._configuration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var plugInManager = new PlugInManager(this._configuration.PlugInConfigurations, NullLoggerFactory.Instance, null, null);
        plugInManager.DeactivatePlugIn<OlympiadPlugIn>(); // Its files are shared by all game contexts of the process.
        var gameContext = new PvpGameContext(this._configuration, contextProvider, this._mapInitializer, plugInManager);
        this._mapInitializer.PlugInManager = gameContext.PlugInManager;
        this._mapInitializer.PathFinderPool = gameContext.PathFinderPool;
        this._gameContext = gameContext;
        this._lorencia = (await gameContext.GetMapAsync(0).ConfigureAwait(false))!;
    }

    /// <summary>
    /// Disposes the created games.
    /// </summary>
    [TearDown]
    public async Task DisposeGamesAsync()
    {
        foreach (var game in this._games)
        {
            await game.DisposeAsync().ConfigureAwait(false);
        }

        this._games.Clear();
    }

    /// <summary>
    /// Tests that a plain hit, a targeted skill and area skills with the cursor on the other player (Ctrl) don't hurt him
    /// in the Devil Square, but do in the Blood Castle and outside of the events.
    /// </summary>
    /// <param name="eventType">The type of the event; <c>null</c>, if the players aren't in an event.</param>
    /// <param name="isHurtExpected">If set to <c>true</c>, the attacks are expected to hurt.</param>
    /// <returns>The task.</returns>
    [TestCase(MiniGameType.DevilSquare, false)]
    [TestCase(MiniGameType.BloodCastle, true)]
    [TestCase(null, true)]
    public async Task AttacksOfPlayersAsync(MiniGameType? eventType, bool isHurtExpected)
    {
        var (attacker, target) = await this.CreateFightersAsync(eventType).ConfigureAwait(false);

        var hurtByHit = await AttackUntilHurtAsync(attacker, target, () => new HitAction().HitAsync(attacker, target, 120, Direction.East)).ConfigureAwait(false);
        var hurtBySkill = await AttackUntilHurtAsync(attacker, target, () => new TargetedSkillDefaultPlugin().PerformSkillAsync(attacker, target, (ushort)EnergyBallNumber)).ConfigureAwait(false);
        var hurtByAreaSkill = await AttackUntilHurtAsync(attacker, target, () => new AreaSkillAttackAction().AttackAsync(attacker, target.Id, (ushort)HellfireNumber, attacker.Position, 0)).ConfigureAwait(false);
        var hurtByPet = await AttackUntilHurtAsync(attacker, target, async () => await target.AttackByAsync(new AttackerSurrogate(attacker, attacker.Attributes!), null, false).ConfigureAwait(false)).ConfigureAwait(false);
        var hurtBySummon = await AttackUntilHurtAsync(attacker, target, async () => await target.AttackByAsync(this.CreateMonster(new SummonedMonsterIntelligence(attacker)), null, false).ConfigureAwait(false)).ConfigureAwait(false);
        var hurtByMonster = await AttackUntilHurtAsync(attacker, target, async () => await target.AttackByAsync(this.CreateMonster(new Mock<INpcIntelligence>().Object), null, false).ConfigureAwait(false)).ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(hurtByHit, Is.EqualTo(isHurtExpected), "plain hit");
            Assert.That(hurtBySkill, Is.EqualTo(isHurtExpected), "targeted skill");
            Assert.That(hurtByAreaSkill, Is.EqualTo(isHurtExpected), "area skill");
            Assert.That(hurtByPet, Is.EqualTo(isHurtExpected), "pet");
            Assert.That(hurtBySummon, Is.EqualTo(isHurtExpected), "summoned monster");
            Assert.That(hurtByMonster, Is.True, "monster of the event");
        });
    }

    /// <summary>
    /// Tests that a skill neither poisons nor pushes another player in the Devil Square.
    /// </summary>
    /// <param name="eventType">The type of the event.</param>
    /// <param name="isEffectExpected">If set to <c>true</c>, the effects are expected.</param>
    /// <returns>The task.</returns>
    [TestCase(MiniGameType.DevilSquare, false)]
    [TestCase(MiniGameType.BloodCastle, true)]
    public async Task EffectsOfSkillsAsync(MiniGameType eventType, bool isEffectExpected)
    {
        var (attacker, target) = await this.CreateFightersAsync(eventType).ConfigureAwait(false);
        var wasPoisoned = false;
        var wasPushed = false;
        for (var i = 0; i < Casts && !(wasPoisoned && wasPushed); i++)
        {
            RestoreHealthAndMana(attacker);
            RestoreHealthAndMana(target);
            await new TargetedSkillDefaultPlugin().PerformSkillAsync(attacker, target, (ushort)PoisonNumber).ConfigureAwait(false);
            wasPoisoned |= target.Attributes![Stats.IsPoisoned] > 0;
            if (!wasPushed)
            {
                await target.MoveRandomlyAsync(attacker).ConfigureAwait(false);
                wasPushed = target.Position != TargetPosition;
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(wasPoisoned, Is.EqualTo(isEffectExpected), "poison");
            Assert.That(wasPushed, Is.EqualTo(isEffectExpected), "push");
        });
    }

    /// <summary>
    /// Tests that the poison and the reflected damage of another player, whose hit landed before the Devil Square was entered,
    /// don't hurt in there. The poison of a monster still does.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task LateDamageOfPlayersAsync()
    {
        var (attacker, target) = await this.CreateFightersAsync(MiniGameType.DevilSquare).ConfigureAwait(false);
        RestoreHealthAndMana(target);

        await target.ApplyPoisonDamageAsync(attacker, 50).ConfigureAwait(false);
        await target.ReflectDamageAsync(attacker, 50).ConfigureAwait(false);
        await target.ApplyBleedingDamageAsync(attacker, 50).ConfigureAwait(false);
        var hurtByPlayer = IsHurt(target);
        await target.ApplyPoisonDamageAsync(new Mock<IAttacker>().Object, 50).ConfigureAwait(false);
        var hurtByMonster = IsHurt(target);

        Assert.Multiple(() =>
        {
            Assert.That(hurtByPlayer, Is.False, "player");
            Assert.That(hurtByMonster, Is.True, "monster");
        });
    }

    /// <summary>
    /// Tests that a player who attacks in the Devil Square doesn't become a murderer and that no self-defense starts.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task AttackHasNoConsequencesAsync()
    {
        var (attacker, target) = await this.CreateFightersAsync(MiniGameType.DevilSquare).ConfigureAwait(false);
        target.Attributes![Stats.CurrentShield] = 0;
        target.Attributes![Stats.CurrentHealth] = 1;
        for (var i = 0; i < Casts; i++)
        {
            await new HitAction().HitAsync(attacker, target, 120, Direction.East).ConfigureAwait(false);
        }

        Assert.Multiple(() =>
        {
            Assert.That(target.IsAlive, Is.True);
            Assert.That(attacker.SelectedCharacter!.State, Is.EqualTo(HeroState.New));
            Assert.That(attacker.IsSelfDefenseActive(target), Is.False);
        });
    }

    /// <summary>
    /// Tests that bots and offline players don't attack a murderer in the Devil Square, because it would have no effect.
    /// </summary>
    /// <param name="eventType">The type of the event.</param>
    /// <param name="isLegalExpected">If set to <c>true</c>, the murderer is a legal target.</param>
    /// <returns>The task.</returns>
    [TestCase(MiniGameType.DevilSquare, false)]
    [TestCase(MiniGameType.BloodCastle, true)]
    public async Task BotsAttackMurdererAsync(MiniGameType eventType, bool isLegalExpected)
    {
        var (attacker, target) = await this.CreateFightersAsync(eventType).ConfigureAwait(false);
        target.SelectedCharacter!.State = HeroState.PlayerKiller2ndStage;

        Assert.That(BotPvpRules.IsLegalPvpTarget(attacker, target), Is.EqualTo(isLegalExpected));
    }

    private Monster CreateMonster(INpcIntelligence intelligence)
    {
        // A strong monster, so that it hurts within a few attacks.
        var definition = this._configuration.Monsters.Where(m => m.ObjectKind == NpcObjectKind.Monster).MaxBy(m => m[Stats.MaximumPhysBaseDmg])!;
        var spawnArea = new MonsterSpawnArea { MonsterDefinition = definition, GameMap = this._lorencia.Definition, X1 = 52, X2 = 52, Y1 = 127, Y2 = 127, Quantity = 1 };
        var monster = new Monster(spawnArea, definition, this._lorencia, NullDropGenerator.Instance, intelligence, this._gameContext.PlugInManager, this._gameContext.PathFinderPool);
        monster.Initialize();
        return monster;
    }

    private async ValueTask<(Player Attacker, Player Target)> CreateFightersAsync(MiniGameType? eventType)
    {
        var attacker = await this.CreateWizardAsync(AttackerPosition).ConfigureAwait(false);
        var target = await this.CreateWizardAsync(TargetPosition).ConfigureAwait(false);
        await target.AddObserverAsync(attacker).ConfigureAwait(false);
        if (eventType is { } type)
        {
            var definition = this._configuration.MiniGameDefinitions.First(d => d.Type == type && d.GameLevel == 1);
            var key = new MiniGameMapKey(0, 1, string.Empty);
            MiniGameContext game = type == MiniGameType.DevilSquare
                ? new DevilSquareContext(key, definition, this._gameContext, this._mapInitializer)
                : new BloodCastleContext(key, definition, this._gameContext, this._mapInitializer);
            this._games.Add(game);
            attacker.CurrentMiniGame = game;
            target.CurrentMiniGame = game;
        }

        return (attacker, target);
    }

    /// <summary>
    /// Repeats the attack up to <see cref="Casts"/> times and tells whether the target got hurt.
    /// </summary>
    private static async ValueTask<bool> AttackUntilHurtAsync(Player attacker, Player target, Func<ValueTask> attackAsync)
    {
        for (var i = 0; i < Casts; i++)
        {
            RestoreHealthAndMana(attacker);
            RestoreHealthAndMana(target);
            await attackAsync().ConfigureAwait(false);
            if (IsHurt(target))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsHurt(Player player)
    {
        var attributes = player.Attributes!;
        return attributes[Stats.CurrentHealth] < attributes[Stats.MaximumHealth]
               || attributes[Stats.CurrentShield] < attributes[Stats.MaximumShield];
    }

    private static void RestoreHealthAndMana(Player player)
    {
        var attributes = player.Attributes!;
        attributes[Stats.CurrentHealth] = attributes[Stats.MaximumHealth];
        attributes[Stats.CurrentShield] = attributes[Stats.MaximumShield];
        attributes[Stats.CurrentMana] = attributes[Stats.MaximumMana];
        attributes[Stats.CurrentAbility] = attributes[Stats.MaximumAbility];
    }

    private async ValueTask<Player> CreateWizardAsync(Point position)
    {
        var characterClass = this._configuration.CharacterClasses.Single(c => c.Number == DarkWizardNumber);
        var character = PlayerTestHelper.CreateCharacter(this._gameContext);
        character.CharacterClass = characterClass;
        character.Attributes.Clear();
        foreach (var attributeDefinition in characterClass.StatAttributes)
        {
            character.Attributes.Add(new StatAttribute(attributeDefinition.Attribute!, attributeDefinition.BaseValue));
        }

        character.CurrentMap = this._lorencia.Definition;
        character.PositionX = position.X;
        character.PositionY = position.Y;

        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext, character).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        var attributes = player.Attributes!;
        attributes[Stats.Level] = 300;
        attributes[Stats.BaseEnergy] = 1000;
        attributes[Stats.BaseVitality] = 1000;
        attributes[Stats.BaseAgility] = 300;
        foreach (var number in new[] { HellfireNumber, EnergyBallNumber, PoisonNumber })
        {
            await player.SkillList!.AddLearnedSkillAsync(this._configuration.Skills.Single(s => s.Number == number)).ConfigureAwait(false);
        }

        player.Position = position;
        if (player.CurrentMap != this._lorencia)
        {
            player.SetCurrentMapSilently(this._lorencia);
        }

        if (!this._lorencia.GetAttackablesInRange(position, 0).Contains(player))
        {
            await this._lorencia.AddAsync(player).ConfigureAwait(false);
        }

        player.IsAlive = true;
        Assert.That(player.IsAtSafezone(), Is.EqualTo(this._lorencia.Terrain.SafezoneMap[position.X, position.Y]), "precondition: safezone state of the position");
        return player;
    }

    /// <summary>
    /// A game context on which players may attack each other, like on the live servers.
    /// </summary>
    private sealed class PvpGameContext(GameConfiguration configuration, IPersistenceContextProvider contextProvider, IMapInitializer mapInitializer, PlugInManager plugInManager)
        : GameContext(configuration, contextProvider, mapInitializer, NullLoggerFactory.Instance, plugInManager, NullDropGenerator.Instance, new ConfigurationChangeMediator())
    {
        /// <inheritdoc />
        public override bool PvpEnabled => true;
    }
}
