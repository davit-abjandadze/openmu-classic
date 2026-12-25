// <copyright file="AreaSkillPvpIntegrationTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.GameLogic.PlayerActions.Skills;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Casts the real area skills of the classic data at players in Lorencia, through
/// <see cref="AreaSkillAttackAction"/> down to the damage, and checks who gets hurt.
/// The handling of the target id is tested in <see cref="AreaSkillPlayerTargetTest"/>.
/// </summary>
[TestFixture]
public class AreaSkillPvpIntegrationTest
{
    private const short HellfireNumber = 10;
    private const short EvilSpiritNumber = 9;
    private const short EnergyBallNumber = 17;
    private const byte DarkWizardNumber = 0;

    /// <summary>
    /// The number of casts after which a hit is expected: a hit on a player may miss.
    /// </summary>
    private const int Casts = 30;

    private static readonly Point AttackerPosition = new(50, 127);
    private static readonly Point TargetPosition = new(51, 127);

    private GameConfiguration _configuration = null!;
    private IGameContext _gameContext = null!;
    private GameMap _lorencia = null!;
    private bool _classicAreaSkillHitsPlayer;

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
        this._classicAreaSkillHitsPlayer = this._configuration.AreaSkillHitsPlayer;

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
    /// Restores the configuration value which some tests change.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._configuration.AreaSkillHitsPlayer = true;
    }

    /// <summary>
    /// Tests that the classic data lets area skills hit players at all.
    /// </summary>
    [Test]
    public void ClassicDataLetsAreaSkillsHitPlayers()
    {
        Assert.That(this._classicAreaSkillHitsPlayer, Is.True);
    }

    /// <summary>
    /// Tests that Hellfire doesn't hurt a stranger next to the wizard, who wasn't
    /// attacked explicitly. The client sends Hellfire without a target, even when
    /// Ctrl is held or the PvP mode is on.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task HellfireSparesBystanderAsync()
    {
        var attacker = await this.CreateWizardAsync(AttackerPosition).ConfigureAwait(false);
        var target = await this.CreateWizardAsync(TargetPosition).ConfigureAwait(false);

        Assert.That(await this.CastUntilHurtAsync(attacker, HellfireNumber, target, AreaSkillTargetSelector.UndefinedTarget).ConfigureAwait(false), Is.False);
    }

    /// <summary>
    /// Tests that Evil Spirit, whose hits are delivered with a delay, doesn't hurt a bystander.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task EvilSpiritSparesBystanderAsync()
    {
        var attacker = await this.CreateWizardAsync(AttackerPosition).ConfigureAwait(false);
        var target = await this.CreateWizardAsync(TargetPosition).ConfigureAwait(false);

        Assert.That(await this.CastUntilHurtAsync(attacker, EvilSpiritNumber, target, AreaSkillTargetSelector.UndefinedTarget, TimeSpan.FromMilliseconds(1500)).ConfigureAwait(false), Is.False);
    }

    /// <summary>
    /// Tests that the own id as extra target, which a former client version sent
    /// with Ctrl or the PvP mode, neither hurts a bystander nor the attacker.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OwnIdHurtsNobodyAsync()
    {
        var attacker = await this.CreateWizardAsync(AttackerPosition).ConfigureAwait(false);
        var target = await this.CreateWizardAsync(TargetPosition).ConfigureAwait(false);

        var targetHurt = await this.CastUntilHurtAsync(attacker, HellfireNumber, target, ViewExtensions.ConstantPlayerId).ConfigureAwait(false);
        var attackerHurt = IsHurt(attacker);

        Assert.Multiple(() =>
        {
            Assert.That(targetHurt, Is.False, "bystander");
            Assert.That(attackerHurt, Is.False, "attacker");
        });
    }

    /// <summary>
    /// Tests that Evil Spirit, whose hits are delivered with a delay, hurts the
    /// player under the cursor (the explicit target), but not the one next to him.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task EvilSpiritHurtsOnlyExplicitTargetAsync()
    {
        var attacker = await this.CreateWizardAsync(AttackerPosition).ConfigureAwait(false);
        var target = await this.CreateWizardAsync(TargetPosition).ConfigureAwait(false);
        var bystander = await this.CreateWizardAsync(new Point(AttackerPosition.X, (byte)(AttackerPosition.Y + 1))).ConfigureAwait(false);

        var delay = TimeSpan.FromMilliseconds(1500);
        var targetHurt = await this.CastUntilHurtAsync(attacker, EvilSpiritNumber, target, target.Id, delay).ConfigureAwait(false);
        var bystanderHurt = await this.CastUntilHurtAsync(attacker, EvilSpiritNumber, bystander, target.Id, delay).ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(targetHurt, Is.True, "explicit target");
            Assert.That(bystanderHurt, Is.False, "bystander");
        });
    }

    /// <summary>
    /// Tests that the player whom the client sends as explicit target (a forced
    /// attack with the cursor on him) is hurt, but a bystander next to him isn't.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task HellfireHurtsOnlyExplicitTargetAsync()
    {
        var attacker = await this.CreateWizardAsync(AttackerPosition).ConfigureAwait(false);
        var target = await this.CreateWizardAsync(TargetPosition).ConfigureAwait(false);
        var bystander = await this.CreateWizardAsync(new Point(AttackerPosition.X, (byte)(AttackerPosition.Y + 1))).ConfigureAwait(false);

        var targetHurt = await this.CastUntilHurtAsync(attacker, HellfireNumber, target, target.Id).ConfigureAwait(false);
        var bystanderHurt = await this.CastUntilHurtAsync(attacker, HellfireNumber, bystander, target.Id).ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(targetHurt, Is.True, "explicit target");
            Assert.That(bystanderHurt, Is.False, "bystander");
        });
    }

    /// <summary>
    /// Tests that a player who attacks another player himself (e.g. with Ctrl) hurts him also while his MU Helper is
    /// running, with immediate and with delayed hits, but never a bystander.
    /// </summary>
    /// <param name="skillNumber">The number of the skill.</param>
    /// <param name="hitDelayMs">The time until the hits of the skill landed, in milliseconds.</param>
    /// <param name="sparingCasts">The number of casts which must not hurt the others.</param>
    /// <returns>The task.</returns>
    [TestCase(HellfireNumber, 0, Casts)]
    [TestCase(EvilSpiritNumber, 1500, 5)]
    public async Task RunningHelperLetsSkillsHurtOnlyExplicitTargetAsync(short skillNumber, int hitDelayMs, int sparingCasts)
    {
        var attacker = await this.CreateWizardAsync(AttackerPosition).ConfigureAwait(false);
        var target = await this.CreateWizardAsync(TargetPosition).ConfigureAwait(false);
        var bystander = await this.CreateWizardAsync(new Point(AttackerPosition.X, (byte)(AttackerPosition.Y + 1))).ConfigureAwait(false);
        attacker.Attributes!.AddElement(new ConstantElement(1), Stats.IsMuHelperActive);

        var delay = TimeSpan.FromMilliseconds(hitDelayMs);
        var targetHurt = await this.CastUntilHurtAsync(attacker, skillNumber, target, target.Id, delay).ConfigureAwait(false);
        var bystanderHurt = await this.CastUntilHurtAsync(attacker, skillNumber, bystander, target.Id, delay, sparingCasts).ConfigureAwait(false);
        var targetHurtByHelper = await this.CastUntilHurtAsync(attacker, skillNumber, target, hitDelay: delay, casts: sparingCasts).ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(targetHurt, Is.True, "explicit target");
            Assert.That(bystanderHurt, Is.False, "bystander");
            Assert.That(targetHurtByHelper, Is.False, "player next to the target of the helper");
        });
    }

    /// <summary>
    /// Tests that a plain hit and a targeted skill hurt the attacked player also while the MU Helper of the attacker is
    /// running, and that the permission ends with the attack: a hit which no client asked for stays blocked.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task RunningHelperLetsTargetedAttacksHurtPlayerAsync()
    {
        var attacker = await this.CreateWizardAsync(AttackerPosition).ConfigureAwait(false);
        var target = await this.CreateWizardAsync(TargetPosition).ConfigureAwait(false);
        await attacker.SkillList!.AddLearnedSkillAsync(this._configuration.Skills.Single(s => s.Number == EnergyBallNumber)).ConfigureAwait(false);
        attacker.Attributes!.AddElement(new ConstantElement(1), Stats.IsMuHelperActive);
        await target.AddObserverAsync(attacker).ConfigureAwait(false);

        var hurtByHit = await AttackUntilHurtAsync(attacker, target, () => new HitAction().HitAsync(attacker, target, 120, Direction.East)).ConfigureAwait(false);
        var hurtBySkill = await AttackUntilHurtAsync(attacker, target, () => new TargetedSkillDefaultPlugin().PerformSkillAsync(attacker, target, (ushort)EnergyBallNumber)).ConfigureAwait(false);
        var hurtWithoutClient = await AttackUntilHurtAsync(attacker, target, async () => await target.AttackByAsync(attacker, null, false).ConfigureAwait(false)).ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(hurtByHit, Is.True, "plain hit");
            Assert.That(hurtBySkill, Is.True, "targeted skill");
            Assert.That(hurtWithoutClient, Is.False, "hit without a named target");
        });
    }

    /// <summary>
    /// Tests that nobody gets hurt when the configuration doesn't allow area skills to hit players.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task NoPlayerIsHurtWhenConfigurationIsOffAsync()
    {
        this._configuration.AreaSkillHitsPlayer = false;
        var attacker = await this.CreateWizardAsync(AttackerPosition).ConfigureAwait(false);
        var target = await this.CreateWizardAsync(TargetPosition).ConfigureAwait(false);

        Assert.That(await this.CastUntilHurtAsync(attacker, HellfireNumber, target).ConfigureAwait(false), Is.False);
    }

    /// <summary>
    /// Tests that Hellfire doesn't hurt a party member.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task HellfireSparesPartyMemberAsync()
    {
        var attacker = await this.CreateWizardAsync(AttackerPosition).ConfigureAwait(false);
        var target = await this.CreateWizardAsync(TargetPosition).ConfigureAwait(false);
        var party = new Party(new PartyManager(5, new NullLogger<Party>()), 5, new NullLogger<Party>());
        attacker.Party = party;
        target.Party = party;

        Assert.That(await this.CastUntilHurtAsync(attacker, HellfireNumber, target).ConfigureAwait(false), Is.False);
    }

    /// <summary>
    /// Tests that Hellfire doesn't hurt a member of the own guild.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task HellfireSparesGuildMemberAsync()
    {
        var attacker = await this.CreateWizardAsync(AttackerPosition).ConfigureAwait(false);
        var target = await this.CreateWizardAsync(TargetPosition).ConfigureAwait(false);
        attacker.GuildStatus = new GuildMemberStatus(1, GuildPosition.GuildMaster);
        target.GuildStatus = new GuildMemberStatus(1, GuildPosition.NormalMember);

        Assert.That(await this.CastUntilHurtAsync(attacker, HellfireNumber, target).ConfigureAwait(false), Is.False);
    }

    /// <summary>
    /// Tests that Hellfire doesn't hurt a player who stands in the safezone.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task HellfireSparesPlayerInSafezoneAsync()
    {
        var (outside, inside) = this.FindSafezoneBorder();
        var attacker = await this.CreateWizardAsync(outside).ConfigureAwait(false);
        var target = await this.CreateWizardAsync(inside).ConfigureAwait(false);

        Assert.That(await this.CastUntilHurtAsync(attacker, HellfireNumber, target).ConfigureAwait(false), Is.False);
    }

    /// <summary>
    /// Tests that during a duel Hellfire hurts the opponent (even of the same guild)
    /// only when the cursor is on him, and never a bystander; and that the
    /// bystander's Hellfire doesn't hurt the duelist.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task DuelistsHurtOpponentOnlyUnderCursorAsync()
    {
        var duelist = await this.CreateWizardAsync(AttackerPosition).ConfigureAwait(false);
        var opponent = await this.CreateWizardAsync(TargetPosition).ConfigureAwait(false);
        var bystander = await this.CreateWizardAsync(new Point(AttackerPosition.X, (byte)(AttackerPosition.Y + 1))).ConfigureAwait(false);
        duelist.GuildStatus = new GuildMemberStatus(1, GuildPosition.GuildMaster);
        opponent.GuildStatus = new GuildMemberStatus(1, GuildPosition.NormalMember);
        var duel = new DuelRoom(new DuelArea(), duelist, opponent) { State = DuelState.DuelStarted };
        duelist.DuelRoom = duel;
        opponent.DuelRoom = duel;

        var opponentHurtWithoutCursor = await this.CastUntilHurtAsync(duelist, HellfireNumber, opponent).ConfigureAwait(false);
        var opponentHurtUnderCursor = await this.CastUntilHurtAsync(duelist, HellfireNumber, opponent, opponent.Id).ConfigureAwait(false);
        var bystanderHurtByDuelist = await this.CastUntilHurtAsync(duelist, HellfireNumber, bystander).ConfigureAwait(false);
        var duelistHurtByBystander = await this.CastUntilHurtAsync(bystander, HellfireNumber, duelist).ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(opponentHurtWithoutCursor, Is.False, "opponent without cursor");
            Assert.That(opponentHurtUnderCursor, Is.True, "opponent under cursor");
            Assert.That(bystanderHurtByDuelist, Is.False, "duelist hurts bystander");
            Assert.That(duelistHurtByBystander, Is.False, "bystander hurts duelist");
        });
    }

    /// <summary>
    /// Casts the skill up to the given number of times and tells whether the target got hurt.
    /// The health is restored before each cast, so the target never dies.
    /// </summary>
    private async ValueTask<bool> CastUntilHurtAsync(Player attacker, short skillNumber, Player target, ushort extraTargetId = AreaSkillTargetSelector.UndefinedTarget, TimeSpan? hitDelay = null, int casts = Casts)
    {
        var action = new AreaSkillAttackAction();
        for (var i = 0; i < casts; i++)
        {
            RestoreHealthAndMana(attacker);
            RestoreHealthAndMana(target);
            await action.AttackAsync(attacker, extraTargetId, (ushort)skillNumber, attacker.Position, 0).ConfigureAwait(false);
            if (hitDelay is { } delay)
            {
                await Task.Delay(delay).ConfigureAwait(false);
            }

            if (IsHurt(target))
            {
                return true;
            }
        }

        return false;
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

    private (Point Outside, Point Inside) FindSafezoneBorder()
    {
        var terrain = this._lorencia.Terrain;
        for (byte x = 1; x < byte.MaxValue; x++)
        {
            for (byte y = 0; y < byte.MaxValue; y++)
            {
                if (terrain.SafezoneMap[x, y] && terrain.WalkMap[x, y]
                    && !terrain.SafezoneMap[x - 1, y] && terrain.WalkMap[x - 1, y])
                {
                    return (new Point((byte)(x - 1), y), new Point(x, y));
                }
            }
        }

        throw new InvalidOperationException("Lorencia has no walkable safezone border.");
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
        foreach (var number in new[] { HellfireNumber, EvilSpiritNumber })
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
}
