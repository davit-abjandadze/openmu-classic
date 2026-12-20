// <copyright file="MultiShotRepeatedHitTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlayerActions.Skills;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Casts the classic Multi-Shot of an Elf at a near and a distant player, through <see cref="AreaSkillAttackAction"/>
/// down to the damage, and checks that the repeated arrows on the near player are reduced by the PvP balance.
/// </summary>
[TestFixture]
public class MultiShotRepeatedHitTest
{
    private const short MultiShotNumber = 235;
    private const short MapNumber = 120;
    private const byte MuseElfNumber = 10;
    private const byte DarkKnightNumber = 4;

    /// <summary>
    /// The casts per distance. A hit on a player may miss, so the damage is averaged.
    /// </summary>
    private const int Casts = 150;

    private static readonly Point ElfPosition = new(30, 30);

    private GameConfiguration _configuration = null!;
    private IGameContext _gameContext = null!;
    private PvpClassBalancePlugIn _balance = null!;
    private PvpClassBalanceConfiguration _classicBalance = null!;
    private Player _elf = null!;
    private Player _target = null!;

    /// <summary>
    /// Creates the classic data, an empty map, an Elf with a bow and a Knight, once for all tests.
    /// The delays of the Multi-Shot arrows are removed, so each cast hits before it returns.
    /// </summary>
    /// <returns>The task.</returns>
    [OneTimeSetUp]
    public async Task CreateGameAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        await new ClassicDataInitialization(contextProvider, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);
        using var context = contextProvider.CreateNewContext();
        this._configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).Single();
        foreach (var plugIn in this._configuration.PlugInConfigurations.Where(c => c.TypeId == typeof(GameLogic.CastleSiege.CastleSiegePlugIn).GUID))
        {
            plugIn.IsActive = false;
        }

        var settings = this._configuration.Skills.Single(s => s.Number == MultiShotNumber).AreaSkillSettings!;
        settings.DelayPerOneDistance = TimeSpan.Zero;
        settings.DelayBetweenHits = TimeSpan.Zero;

        var definition = new BasicModel.GameMapDefinition { Number = MapNumber, Name = "Multi-Shot test", TerrainData = new byte[ushort.MaxValue + 3] };
        definition.ExitGates.Add(new BasicModel.ExitGate { Map = definition, X1 = 20, Y1 = 20, X2 = 22, Y2 = 22, IsSpawnGate = true });
        definition.SafezoneMap = definition;
        this._configuration.Maps.Add(definition);

        var mapInitializer = new MapInitializer(this._configuration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var plugInManager = new PlugInManager(this._configuration.PlugInConfigurations, NullLoggerFactory.Instance, null, new Persistence.Initialization.Updates.ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        var gameContext = new GameContext(this._configuration, contextProvider, mapInitializer, NullLoggerFactory.Instance, plugInManager, NullDropGenerator.Instance, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;
        this._gameContext = gameContext;
        plugInManager.ReadConfigurations(this._configuration.PlugInConfigurations);
        plugInManager.DeactivatePlugIn<OlympiadPlugIn>(); // Its files are shared by all game contexts of the process.
        plugInManager.DeactivatePlugIn<SpeedHackDetectPlugIn>(); // The test casts without the skill's delay.
        this._balance = gameContext.FeaturePlugIns.GetPlugIn<PvpClassBalancePlugIn>()!;
        this._classicBalance = this._balance.Configuration!;

        this._elf = await this.CreatePlayerAsync(MuseElfNumber, ElfPosition).ConfigureAwait(false);
        var attributes = this._elf.Attributes!;
        attributes[Stats.BaseStrength] = 1000;
        attributes[Stats.BaseAgility] = 2000;
        await this._elf.SkillList!.AddLearnedSkillAsync(this._configuration.Skills.Single(s => s.Number == MultiShotNumber)).ConfigureAwait(false);
        Assert.That(await this._elf.Inventory!.AddItemAsync(0, this.CreateItem(4, 15)).ConfigureAwait(false), Is.True, "arrows");
        Assert.That(await this._elf.Inventory.AddItemAsync(1, this.CreateItem(4, 20)).ConfigureAwait(false), Is.True, "Arrow Viper Bow");

        this._target = await this.CreatePlayerAsync(DarkKnightNumber, new Point((byte)(ElfPosition.X + 1), ElfPosition.Y)).ConfigureAwait(false);
        this._target.Attributes![Stats.BaseVitality] = 20000;
        this._target.Attributes[Stats.BaseAgility] = 0;
    }

    /// <summary>
    /// Restores the classic configuration of the PvP balance, which a test may change.
    /// </summary>
    [TearDown]
    public void RestoreBalance()
    {
        this._balance.Configuration = this._classicBalance;
    }

    /// <summary>
    /// Tests that the classic data reduces the repeated Multi-Shot arrows on the same player.
    /// </summary>
    [Test]
    public void ClassicDataReducesRepeatedMultiShotArrows()
    {
        Assert.That(this._balance.GetRepeatedHitFactors(MultiShotNumber), Is.EqualTo(new[] { 1f, 0.3f, 0.1f, 0.05f, 0.05f }));
    }

    /// <summary>
    /// Tests that a Multi-Shot deals much less additional damage to a near player than without the factors:
    /// one arrow hits a distant player, all five arrows hit a near one.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task NearPlayerTakesLittleMoreThanDistantPlayerAsync()
    {
        var reduced = await this.MeasureNearToDistantRatioAsync().ConfigureAwait(false);

        var withoutFactors = new PvpClassBalanceConfiguration
        {
            LevelsPerReset = this._classicBalance.LevelsPerReset,
            Points = this._classicBalance.Points,
            Matchups = this._classicBalance.Matchups,
        };
        this._balance.Configuration = withoutFactors;
        var full = await this.MeasureNearToDistantRatioAsync().ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            // 1 + 0.3 + 0.1 + 0.05 + 0.05 = 1.5
            Assert.That(reduced, Is.InRange(1.1, 2.2), "with the factors");
            Assert.That(full, Is.GreaterThan(3.5), "without the factors");
        });
    }

    private async ValueTask<double> MeasureNearToDistantRatioAsync()
    {
        var near = await this.MeasureDamagePerCastAsync(1).ConfigureAwait(false);
        var distant = await this.MeasureDamagePerCastAsync(6).ConfigureAwait(false);
        Assert.That(distant, Is.GreaterThan(0), "the distant player is hit");
        return near / distant;
    }

    private async ValueTask<double> MeasureDamagePerCastAsync(byte distance)
    {
        await this._target.MoveAsync(new Point((byte)(ElfPosition.X + distance), ElfPosition.Y)).ConfigureAwait(false);
        var action = new AreaSkillAttackAction();
        var rotation = AreaSkillTargetSelector.ConvertAngleToRotation((float)this._elf.Position.GetAngleDegreeTo(this._target.Position));
        var attributes = this._target.Attributes!;
        double damage = 0;
        for (var i = 0; i < Casts; i++)
        {
            Restore(this._elf);
            Restore(this._target);
            this._elf.Attributes![Stats.AmmunitionAmount] = 100; // Each cast uses arrows.
            await action.AttackAsync(this._elf, this._target.Id, (ushort)MultiShotNumber, this._target.Position, rotation).ConfigureAwait(false);
            damage += attributes[Stats.MaximumHealth] - attributes[Stats.CurrentHealth] + attributes[Stats.MaximumShield] - attributes[Stats.CurrentShield];
        }

        return damage / Casts;
    }

    private static void Restore(Player player)
    {
        var attributes = player.Attributes!;
        attributes[Stats.CurrentHealth] = attributes[Stats.MaximumHealth];
        attributes[Stats.CurrentShield] = attributes[Stats.MaximumShield];
        attributes[Stats.CurrentMana] = attributes[Stats.MaximumMana];
        attributes[Stats.CurrentAbility] = attributes[Stats.MaximumAbility];
    }

    private Item CreateItem(byte group, short number)
    {
        var definition = this._configuration.Items.Single(i => i.Group == group && i.Number == number);
        return GameLogic.Administration.GameMasterItemFactory.CreateItem(definition, new ItemSpecification(group, number));
    }

    private async ValueTask<Player> CreatePlayerAsync(byte classNumber, Point position)
    {
        var characterClass = this._configuration.CharacterClasses.Single(c => c.Number == classNumber);
        var character = PlayerTestHelper.CreateCharacter(this._gameContext);
        character.CharacterClass = characterClass;
        character.Attributes.Clear();
        foreach (var attributeDefinition in characterClass.StatAttributes)
        {
            character.Attributes.Add(new StatAttribute(attributeDefinition.Attribute!, attributeDefinition.BaseValue));
        }

        var map = (await this._gameContext.GetMapAsync((ushort)MapNumber).ConfigureAwait(false))!;
        character.CurrentMap = map.Definition;
        character.PositionX = position.X;
        character.PositionY = position.Y;
        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext, character).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        player.Attributes![Stats.Level] = 400;
        await map.AddAsync(player).ConfigureAwait(false);
        await this._gameContext.AddPlayerAsync(player).ConfigureAwait(false);
        player.IsAlive = true;
        Restore(player);
        return player;
    }
}
