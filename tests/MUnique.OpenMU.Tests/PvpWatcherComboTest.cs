// <copyright file="PvpWatcherComboTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlayerActions.Skills;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests how combo attempts of the classic Blade Knight are reported and recorded by the <see cref="PvpWatcher"/>.
/// </summary>
[TestFixture]
[NonParallelizable]
public class PvpWatcherComboTest
{
    private const short Cyclone = 22;
    private const short TwistingSlash = 41;
    private const short DeathStab = 43;
    private const byte BladeKnightNumber = 6;

    private static readonly Point AttackerPosition = new(50, 127);
    private static readonly Point TargetPosition = new(51, 127);

    private GameConfiguration _configuration = null!;
    private IGameContext _gameContext = null!;
    private GameMap _lorencia = null!;
    private CharacterClass _knightClass = null!;

    /// <summary>Creates the classic data and a game context, once for all tests.</summary>
    /// <returns>The task.</returns>
    [OneTimeSetUp]
    public async Task CreateGameAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        await new ClassicDataInitialization(contextProvider, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);
        using var context = contextProvider.CreateNewContext();
        this._configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).Single();
        this._knightClass = this._configuration.CharacterClasses.Single(c => c.Number == BladeKnightNumber);

        var mapInitializer = new MapInitializer(this._configuration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var plugInManager = new PlugInManager(this._configuration.PlugInConfigurations, NullLoggerFactory.Instance, null, null);
        plugInManager.DeactivatePlugIn<OlympiadPlugIn>(); // Its files are shared by all game contexts of the process.
        var gameContext = new GameContext(this._configuration, contextProvider, mapInitializer, NullLoggerFactory.Instance, plugInManager, NullDropGenerator.Instance, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;
        this._gameContext = gameContext;
        this._lorencia = (await gameContext.GetMapAsync(0).ConfigureAwait(false))!;
    }

    /// <summary>Every way how an attempt ends is reported with the number of its skills.</summary>
    /// <param name="skills">The performed skills.</param>
    /// <param name="expected">The reported results.</param>
    /// <returns>The task.</returns>
    [TestCase(new[] { Cyclone, DeathStab, TwistingSlash }, "Completed 3")]
    [TestCase(new[] { Cyclone, DeathStab, TwistingSlash, Cyclone, TwistingSlash, DeathStab }, "Completed 3, Completed 3")]
    [TestCase(new[] { Cyclone, DeathStab }, "")]
    [TestCase(new[] { DeathStab, TwistingSlash }, "None 1, None 1")]
    [TestCase(new[] { Cyclone, DeathStab, DeathStab }, "WrongSkill 3")]
    [TestCase(new[] { Cyclone, Cyclone, DeathStab, TwistingSlash }, "Restarted 2, None 1, None 1")]
    public async Task ReportsAttemptsAsync(short[] skills, string expected)
    {
        var combo = ComboStateMachine.Create(this._knightClass.ComboDefinition!);
        var results = new List<string>();
        combo.AttemptEnded += (result, skillCount) => results.Add($"{result} {skillCount}");
        var completed = 0;
        foreach (var number in skills)
        {
            completed += await combo.RegisterSkillAsync(this.GetSkill(number)).ConfigureAwait(false) ? 1 : 0;
        }

        Assert.That(string.Join(", ", results), Is.EqualTo(expected));
        Assert.That(completed, Is.EqualTo(results.Count(r => r.StartsWith("Completed", StringComparison.Ordinal))));
    }

    /// <summary>An attempt which exceeds the maximum time is reported once, and the late skill counts on its own.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ReportsLateSkillAsync()
    {
        var definition = this._knightClass.ComboDefinition!;
        var maximumTime = definition.MaximumCompletionTime;
        ComboStateMachine combo;
        try
        {
            definition.MaximumCompletionTime = TimeSpan.FromMilliseconds(200);
            combo = ComboStateMachine.Create(definition);
        }
        finally
        {
            definition.MaximumCompletionTime = maximumTime;
        }

        var results = new List<string>();
        combo.AttemptEnded += (result, skillCount) => results.Add($"{result} {skillCount}");
        await combo.RegisterSkillAsync(this.GetSkill(Cyclone)).ConfigureAwait(false);
        await combo.RegisterSkillAsync(this.GetSkill(DeathStab)).ConfigureAwait(false);
        await Task.Delay(300).ConfigureAwait(false);
        await combo.RegisterSkillAsync(this.GetSkill(TwistingSlash)).ConfigureAwait(false);
        await Task.Delay(300).ConfigureAwait(false);
        await combo.RegisterSkillAsync(this.GetSkill(Cyclone)).ConfigureAwait(false);

        Assert.That(string.Join(", ", results), Is.EqualTo("TooLate 2, None 1"));
    }

    /// <summary>
    /// Real skills on a player are recorded from the first one, which opens the fight, on.
    /// Combos after the last hit on the opponent, e.g. on monsters, are not.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task RecordsFightAsync()
    {
        var knight = await this.CreateKnightAsync(AttackerPosition, true).ConfigureAwait(false);
        var opponent = await this.CreateKnightAsync(TargetPosition, false).ConfigureAwait(false);
        var clock = new Clock();
        var saved = PvpWatcher.Current;
        var watcher = new PvpWatcher(clock);
        PvpWatcher.Current = watcher;
        try
        {
            // completed, started again, two loose ones, completed, wrong skill
            foreach (var skill in new[] { Cyclone, DeathStab, TwistingSlash, Cyclone, Cyclone, DeathStab, TwistingSlash, Cyclone, TwistingSlash, DeathStab, Cyclone, DeathStab, DeathStab })
            {
                await this.CastAsync(knight, opponent, skill).ConfigureAwait(false);
            }

            foreach (var skill in new[] { Cyclone, DeathStab, TwistingSlash })
            {
                await knight.ComboState!.RegisterSkillAsync(this.GetSkill(skill)).ConfigureAwait(false);
            }

            clock.Now = clock.Now.AddSeconds(16);
            var fight = JsonSerializer.SerializeToElement(watcher.Drain().Single(), JsonSerializerOptions.Web);
            var sides = fight.GetProperty("sides");
            Assert.Multiple(() =>
            {
                Assert.That(sides[0].GetProperty("profile").GetProperty("canCombo").GetBoolean(), Is.True);
                Assert.That(
                    sides[0].GetProperty("combo").GetRawText(),
                    Is.EqualTo("""{"completed":2,"wrongSkill":1,"restarted":1,"tooLate":0,"comboSkills":6,"otherSkills":7}"""));
                Assert.That(sides[1].GetProperty("profile").GetProperty("canCombo").GetBoolean(), Is.False);
                Assert.That(sides[1].GetProperty("combo").ValueKind, Is.EqualTo(JsonValueKind.Null));
                Assert.That(sides[0].TryGetProperty("pendingCombo", out _), Is.False);
                Assert.That(watcher.Errors, Is.Zero);
            });
        }
        finally
        {
            PvpWatcher.Current = saved;
        }
    }

    /// <summary>A combo which was cut off by the end of a round is no failed attempt of the next one.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task IgnoresAttemptOfLastRoundAsync()
    {
        var knight = await this.CreateKnightAsync(AttackerPosition, true).ConfigureAwait(false);
        var opponent = await this.CreateKnightAsync(TargetPosition, true).ConfigureAwait(false);
        var watcher = new PvpWatcher(new Clock());
        var room = new DuelRoom(new DuelArea(), knight, opponent);
        watcher.Duel(room, true);
        watcher.Hit(knight, opponent, new HitInfo(100, 0, default), null, 90, 0, true);
        watcher.Combo(knight, ComboResult.TooLate, 1);
        watcher.Combo(knight, ComboResult.Completed, 3);
        watcher.Combo(knight, ComboResult.TooLate, 2);
        watcher.Hit(knight, opponent, new HitInfo(100, 0, default), null, 90, 0, true);
        room.ScoreRequester = 2;
        room.State = DuelState.DuelFinished;
        watcher.Duel(room, false);

        var fight = JsonSerializer.SerializeToElement(watcher.Drain().Single(), JsonSerializerOptions.Web);
        Assert.That(
            fight.GetProperty("sides")[0].GetProperty("combo").GetRawText(),
            Is.EqualTo("""{"completed":1,"wrongSkill":0,"restarted":0,"tooLate":1,"comboSkills":3,"otherSkills":2}"""));
    }

    private Skill GetSkill(short number) => this._configuration.Skills.Single(s => s.Number == number);

    private async ValueTask CastAsync(Player attacker, Player target, short number)
    {
        foreach (var player in new[] { attacker, target })
        {
            var attributes = player.Attributes!;
            attributes[Stats.CurrentHealth] = attributes[Stats.MaximumHealth];
            attributes[Stats.CurrentShield] = attributes[Stats.MaximumShield];
            attributes[Stats.CurrentMana] = attributes[Stats.MaximumMana];
            attributes[Stats.CurrentAbility] = attributes[Stats.MaximumAbility];
        }

        // Weapon skills may push the target away.
        attacker.Position = AttackerPosition;
        target.Position = TargetPosition;
        if (number == TwistingSlash)
        {
            await new AreaSkillAttackAction().AttackAsync(attacker, target.Id, (ushort)number, attacker.Position, 0).ConfigureAwait(false);
        }
        else
        {
            await new TargetedSkillDefaultPlugin().PerformSkillAsync(attacker, target, (ushort)number).ConfigureAwait(false);
        }
    }

    private async ValueTask<Player> CreateKnightAsync(Point position, bool canCombo)
    {
        var character = PlayerTestHelper.CreateCharacter(this._gameContext);
        character.Id = Guid.NewGuid();
        character.CharacterClass = this._knightClass;
        character.Attributes.Clear();
        foreach (var attributeDefinition in this._knightClass.StatAttributes)
        {
            character.Attributes.Add(new StatAttribute(attributeDefinition.Attribute!, attributeDefinition.BaseValue));
        }

        if (canCombo && character.Attributes.All(a => a.Definition != Stats.IsSkillComboAvailable))
        {
            character.Attributes.Add(new StatAttribute(Stats.IsSkillComboAvailable, 1));
        }

        character.CurrentMap = this._lorencia.Definition;
        character.PositionX = position.X;
        character.PositionY = position.Y;

        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext, character).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        var attributes = player.Attributes!;
        attributes[Stats.Level] = 300;
        attributes[Stats.BaseStrength] = 1000;
        attributes[Stats.BaseVitality] = 3000;
        attributes[Stats.BaseEnergy] = 1000;
        attributes.AddElement(new SimpleElement(1, AggregateType.AddRaw), Stats.EquippedWeaponCount); // required by the weapon skills
        foreach (var number in new[] { Cyclone, TwistingSlash, DeathStab })
        {
            await player.SkillList!.AddLearnedSkillAsync(this.GetSkill(number)).ConfigureAwait(false);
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
        Assert.That(player.ComboState is not null, Is.EqualTo(canCombo), "precondition: combo of the character");
        return player;
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => this.Now;
    }
}
