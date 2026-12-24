// <copyright file="EvilSpiritRepeatedHitTest.cs" company="MUnique">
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
/// Casts the classic Evil Spirit of a Wizard and of a Gladiator at a near player, through <see cref="AreaSkillAttackAction"/>
/// down to the damage, and checks that only the Wizard's second hit is reduced by the PvP balance.
/// Also checks the damage of the Wizard while a teleport hides him, see <see cref="PvpClassBalanceConfiguration.VanishedDamageFactor"/>,
/// and the damage of the Knight's combo, see <see cref="PvpClassBalanceConfiguration.ComboBonusFactor"/>.
/// </summary>
[TestFixture]
public class EvilSpiritRepeatedHitTest
{
    private const short EvilSpiritNumber = 9;
    private const short LightningNumber = 3;
    private const short IceStormNumber = 39;
    private const short MapNumber = 121;
    private const byte DarkWizardNumber = 0;
    private const byte MagicGladiatorNumber = 12;
    private const byte DarkKnightNumber = 4;

    /// <summary>
    /// The casts per measurement. A hit on a player may miss, so the damage is averaged.
    /// </summary>
    private const int Casts = 400;

    private static readonly Point CasterPosition = new(30, 30);

    private GameConfiguration _configuration = null!;
    private IGameContext _gameContext = null!;
    private PvpClassBalancePlugIn _balance = null!;
    private PvpClassBalanceConfiguration _classicBalance = null!;
    private Player _wizard = null!;
    private Player _gladiator = null!;
    private Player _target = null!;

    /// <summary>
    /// Creates the classic data, an empty map, a Wizard, a Gladiator and a Knight, once for all tests.
    /// The delays of Evil Spirit are removed and its second hit always lands, so each cast hits twice before it returns.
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

        var settings = this._configuration.Skills.Single(s => s.Number == EvilSpiritNumber).AreaSkillSettings!;
        settings.DelayPerOneDistance = TimeSpan.Zero;
        settings.DelayBetweenHits = TimeSpan.Zero;
        settings.HitChancePerDistanceMultiplier = 1;

        var definition = new BasicModel.GameMapDefinition { Number = MapNumber, Name = "Evil Spirit test", TerrainData = new byte[ushort.MaxValue + 3] };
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

        // The caster which isn't measured stands far away, so it is never in the area.
        this._wizard = await this.CreateCasterAsync(DarkWizardNumber, CasterPosition).ConfigureAwait(false);
        this._gladiator = await this.CreateCasterAsync(MagicGladiatorNumber, new Point(200, 200)).ConfigureAwait(false);
        this._target = await this.CreatePlayerAsync(DarkKnightNumber, new Point((byte)(CasterPosition.X + 1), CasterPosition.Y)).ConfigureAwait(false);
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
        this._wizard.IsTeleporting = false;
        this._wizard.LastTeleportEnd = default;
    }

    /// <summary>
    /// Tests that an area spell and a spell with a target deal only the configured part of their damage to a player
    /// when the Wizard casts them while a teleport hides him.
    /// </summary>
    /// <param name="skillNumber">The number of the spell.</param>
    /// <returns>The task.</returns>
    [TestCase(EvilSpiritNumber)]
    [TestCase(LightningNumber)]
    public async Task SpellOfVanishedWizardDealsReducedDamageAsync(short skillNumber)
    {
        var visible = await this.MeasureDamagePerCastAsync(this._wizard, skillNumber).ConfigureAwait(false);
        this._wizard.IsTeleporting = true;
        var vanished = await this.MeasureDamagePerCastAsync(this._wizard, skillNumber).ConfigureAwait(false);

        Assert.That(visible, Is.GreaterThan(0), "the Wizard hits");
        Assert.That(vanished / visible, Is.EqualTo(ClassicPvpClassBalance.VanishedDamageFactor).Within(0.03));
    }

    /// <summary>
    /// Tests that the start of the spell counts: one which was cast before the teleport hits with its full damage while the Wizard is hidden,
    /// and one which was cast in the meantime stays reduced when he appears before it hits.
    /// </summary>
    /// <param name="castWhileVanished">Whether the Wizard casts while he is hidden; otherwise, he vanishes between cast and hit.</param>
    /// <returns>The task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task StartOfTheSpellDecidesAboutTheReductionAsync(bool castWhileVanished)
    {
        var expected = await this.MeasureDamagePerCastAsync(this._wizard).ConfigureAwait(false) * (castWhileVanished ? ClassicPvpClassBalance.VanishedDamageFactor : 1);
        var settings = this._configuration.Skills.Single(s => s.Number == EvilSpiritNumber).AreaSkillSettings!;
        settings.DelayPerOneDistance = TimeSpan.FromMilliseconds(40);
        try
        {
            const int casts = 40;
            var action = new AreaSkillAttackAction();
            var attributes = this._target.Attributes!;
            double damage = 0;
            for (var i = 0; i < casts; i++)
            {
                Restore(this._wizard);
                Restore(this._target);
                this._wizard.IsTeleporting = castWhileVanished;
                await action.AttackAsync(this._wizard, this._target.Id, (ushort)EvilSpiritNumber, this._target.Position, 0).ConfigureAwait(false);
                this._wizard.IsTeleporting = !castWhileVanished;
                await Task.Delay(100).ConfigureAwait(false);
                damage += GetLostHealth(attributes);
            }

            Assert.That(damage / casts / expected, Is.EqualTo(1).Within(0.35));
        }
        finally
        {
            settings.DelayPerOneDistance = TimeSpan.Zero;
        }
    }

    /// <summary>
    /// Tests that Ice Storm slows a player, but not when the Wizard casts it while a teleport hides him or right after it,
    /// when his client doesn't show him yet.
    /// </summary>
    /// <param name="isTeleporting">Whether the teleport hides the Wizard.</param>
    /// <param name="millisecondsSinceTeleport">The time since the end of the last teleport.</param>
    /// <param name="slows">Whether some of the spells slow the target.</param>
    /// <returns>The task.</returns>
    [TestCase(false, 60000, true)]
    [TestCase(true, 60000, false)]
    [TestCase(false, 0, false)]
    public async Task IceStormOfVanishedWizardDoesNotSlowAsync(bool isTeleporting, int millisecondsSinceTeleport, bool slows)
    {
        await this._gladiator.MoveAsync(new Point(200, 200)).ConfigureAwait(false);
        await this._wizard.MoveAsync(CasterPosition).ConfigureAwait(false);
        var effect = this._configuration.Skills.Single(s => s.Number == IceStormNumber).MagicEffectDef!.Number;
        var action = new AreaSkillAttackAction();
        var slowed = 0;
        this._wizard.IsTeleporting = isTeleporting;
        for (var i = 0; i < Casts; i++)
        {
            Restore(this._wizard);
            Restore(this._target);
            this._wizard.LastTeleportEnd = DateTime.UtcNow.AddMilliseconds(-millisecondsSinceTeleport);
            await action.AttackAsync(this._wizard, this._target.Id, (ushort)IceStormNumber, this._target.Position, 0).ConfigureAwait(false);
            if (this._target.MagicEffectList.GetActiveEffectsSnapshot().FirstOrDefault(e => e.Id == effect) is { } active)
            {
                slowed++;
                await active.DisposeAsync().ConfigureAwait(false);
            }
        }

        Assert.That(slowed, slows ? Is.GreaterThan(0) : Is.EqualTo(0));
    }

    /// <summary>
    /// Tests that the start of the spell also decides about its effect: a hit of a spell which was cast before the teleport slows
    /// while the Wizard is hidden, and one which was cast in the meantime doesn't slow after he appeared.
    /// </summary>
    /// <param name="castWhileVanished">Whether the Wizard cast while he was hidden; otherwise, he vanished between cast and hit.</param>
    /// <returns>The task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task StartOfTheSpellDecidesAboutTheSlowAsync(bool castWhileVanished)
    {
        await this._wizard.MoveAsync(CasterPosition).ConfigureAwait(false);
        var iceStorm = this._wizard.SkillList!.GetSkill((ushort)IceStormNumber)!;
        this._wizard.IsTeleporting = castWhileVanished;
        var startFactor = PvpClassBalancePlugIn.GetVanishedDamageFactor(this._wizard, this._target);
        this._wizard.IsTeleporting = !castWhileVanished;
        var slowed = 0;
        for (var i = 0; i < Casts; i++)
        {
            if (await this._target.TryApplyElementalEffectsAsync(this._wizard, iceStorm, new HitInfo(10, 0, DamageAttributes.Undefined), startFactor).ConfigureAwait(false))
            {
                slowed++;
                await this._target.MagicEffectList.GetActiveEffectsSnapshot().First(e => e.Id == iceStorm.Skill!.MagicEffectDef!.Number).DisposeAsync().ConfigureAwait(false);
            }
        }

        Assert.That(slowed, castWhileVanished ? Is.EqualTo(0) : Is.GreaterThan(0));
    }

    /// <summary>
    /// Tests that the damage to monsters stays the same while a teleport hides the Wizard, and that the balance reduces nothing by default.
    /// </summary>
    [Test]
    public void VanishedWizardIsOnlyReducedAgainstPlayers()
    {
        this._wizard.IsTeleporting = true;

        Assert.Multiple(() =>
        {
            Assert.That(PvpClassBalancePlugIn.GetVanishedDamageFactor(this._wizard, this._target), Is.EqualTo(ClassicPvpClassBalance.VanishedDamageFactor));
            Assert.That(PvpClassBalancePlugIn.GetVanishedDamageFactor(this._wizard, new Mock<IAttackable>().Object), Is.EqualTo(1));
            Assert.That(PvpClassBalancePlugIn.GetVanishedDamageFactor(this._target, this._wizard), Is.EqualTo(1), "nothing hides the Knight");
            Assert.That(new PvpClassBalanceConfiguration().VanishedDamageFactor, Is.EqualTo(1));
        });
    }

    /// <summary>
    /// Tests that a combo on a player adds only the configured part of the combo bonus, and that a combo keeps the full bonus by default.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ComboOnPlayerAddsReducedBonusAsync()
    {
        this._target.Attributes![Stats.BaseStrength] = 4000;
        var bonus = this._target.Attributes[Stats.ComboBonus];
        var normal = await this.MeasureKnightHitAsync(false).ConfigureAwait(false);
        var reduced = await this.MeasureKnightHitAsync(true).ConfigureAwait(false) - normal;
        this._balance.Configuration = new PvpClassBalanceConfiguration
        {
            LevelsPerReset = this._classicBalance.LevelsPerReset,
            Points = this._classicBalance.Points,
            Matchups = this._classicBalance.Matchups,
        };
        var full = await this.MeasureKnightHitAsync(true).ConfigureAwait(false) - normal;

        Assert.Multiple(() =>
        {
            Assert.That(bonus, Is.GreaterThan(1000));
            Assert.That(full, Is.GreaterThan(0));
            Assert.That(reduced / full, Is.EqualTo(ClassicPvpClassBalance.ComboBonusFactor).Within(0.05));
        });
    }

    /// <summary>
    /// Tests that the classic data reduces Evil Spirit's second hit for the Wizard line only.
    /// </summary>
    [Test]
    public void ClassicDataReducesEvilSpiritOfWizardsOnly()
    {
        Assert.Multiple(() =>
        {
            Assert.That(this._balance.GetRepeatedHitFactors(EvilSpiritNumber, DarkWizardNumber), Is.EqualTo(ClassicPvpClassBalance.EvilSpiritRepeatedHitFactors));
            Assert.That(this._balance.GetRepeatedHitFactors(EvilSpiritNumber, 2), Is.EqualTo(ClassicPvpClassBalance.EvilSpiritRepeatedHitFactors), "Soul Master");
            Assert.That(this._balance.GetRepeatedHitFactors(EvilSpiritNumber, MagicGladiatorNumber), Is.Null, "Magic Gladiator");
        });
    }

    /// <summary>
    /// Tests that the Wizard's two hits of one Evil Spirit deal (1 + second factor) / 2 of their damage without the factors,
    /// and that the Gladiator's damage stays the same.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OnlyTheWizardsSecondHitIsReducedAsync()
    {
        var wizardReduced = await this.MeasureDamagePerCastAsync(this._wizard).ConfigureAwait(false);
        var gladiatorClassic = await this.MeasureDamagePerCastAsync(this._gladiator).ConfigureAwait(false);

        this._balance.Configuration = new PvpClassBalanceConfiguration
        {
            LevelsPerReset = this._classicBalance.LevelsPerReset,
            Points = this._classicBalance.Points,
            Matchups = this._classicBalance.Matchups,
            PotionVitalityShare = this._classicBalance.PotionVitalityShare,
            VitalityDamages = this._classicBalance.VitalityDamages,
            RepeatedHits = this._classicBalance.RepeatedHits.Where(r => r.SkillNumber != EvilSpiritNumber).ToList(),
        };
        var wizardFull = await this.MeasureDamagePerCastAsync(this._wizard).ConfigureAwait(false);
        var gladiatorFull = await this.MeasureDamagePerCastAsync(this._gladiator).ConfigureAwait(false);

        var expected = (1 + ClassicPvpClassBalance.EvilSpiritRepeatedHitFactors[1]) / 2;
        Assert.Multiple(() =>
        {
            Assert.That(wizardFull, Is.GreaterThan(0), "the Wizard hits");
            Assert.That(gladiatorFull, Is.GreaterThan(0), "the Gladiator hits");
            Assert.That(wizardReduced / wizardFull, Is.EqualTo(expected).Within(0.1), "Wizard");
            Assert.That(gladiatorClassic / gladiatorFull, Is.EqualTo(1).Within(0.1), "Gladiator");
        });
    }

    private static void Restore(Player player)
    {
        var attributes = player.Attributes!;
        attributes[Stats.CurrentHealth] = attributes[Stats.MaximumHealth];
        attributes[Stats.CurrentShield] = attributes[Stats.MaximumShield];
        attributes[Stats.CurrentMana] = attributes[Stats.MaximumMana];
        attributes[Stats.CurrentAbility] = attributes[Stats.MaximumAbility];
    }

    private static double GetLostHealth(IAttributeSystem attributes)
        => attributes[Stats.MaximumHealth] - attributes[Stats.CurrentHealth] + attributes[Stats.MaximumShield] - attributes[Stats.CurrentShield];

    /// <summary>
    /// Gets the average damage of the Knight's hits on the Wizard. Misses don't count.
    /// </summary>
    private async ValueTask<double> MeasureKnightHitAsync(bool isCombo)
    {
        double damage = 0;
        var hits = 0;
        for (var i = 0; i < Casts * 10; i++)
        {
            var hit = await this._target.CalculateDamageAsync(this._wizard, null, isCombo).ConfigureAwait(false);
            if (hit.HealthDamage + hit.ShieldDamage > 0)
            {
                damage += hit.HealthDamage + hit.ShieldDamage;
                hits++;
            }
        }

        return hits == 0 ? 0 : damage / hits;
    }

    private async ValueTask<double> MeasureDamagePerCastAsync(Player caster, short skillNumber = EvilSpiritNumber)
    {
        var other = caster == this._wizard ? this._gladiator : this._wizard;
        await other.MoveAsync(new Point(200, 200)).ConfigureAwait(false);
        await caster.MoveAsync(CasterPosition).ConfigureAwait(false);
        var action = new AreaSkillAttackAction();
        var targetedAction = new TargetedSkillDefaultPlugin();
        var rotation = AreaSkillTargetSelector.ConvertAngleToRotation((float)caster.Position.GetAngleDegreeTo(this._target.Position));
        var attributes = this._target.Attributes!;
        double damage = 0;
        for (var i = 0; i < Casts; i++)
        {
            Restore(caster);
            Restore(this._target);
            if (skillNumber == EvilSpiritNumber)
            {
                await action.AttackAsync(caster, this._target.Id, (ushort)skillNumber, this._target.Position, rotation).ConfigureAwait(false);
            }
            else
            {
                await targetedAction.PerformSkillAsync(caster, this._target, (ushort)skillNumber).ConfigureAwait(false);
            }

            damage += GetLostHealth(attributes);
        }

        return damage / Casts;
    }

    private async ValueTask<Player> CreateCasterAsync(byte classNumber, Point position)
    {
        var caster = await this.CreatePlayerAsync(classNumber, position).ConfigureAwait(false);
        caster.Attributes![Stats.BaseEnergy] = 2000;
        caster.Attributes[Stats.BaseAgility] = 1000;
        await caster.SkillList!.AddLearnedSkillAsync(this._configuration.Skills.Single(s => s.Number == EvilSpiritNumber)).ConfigureAwait(false);
        await caster.SkillList!.AddLearnedSkillAsync(this._configuration.Skills.Single(s => s.Number == LightningNumber)).ConfigureAwait(false);
        await caster.SkillList!.AddLearnedSkillAsync(this._configuration.Skills.Single(s => s.Number == IceStormNumber)).ConfigureAwait(false);
        Restore(caster);
        return caster;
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
