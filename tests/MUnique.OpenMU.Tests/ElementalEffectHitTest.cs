// <copyright file="ElementalEffectHitTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests that elemental effects (like the freeze of Ice Arrow) are only applied by hits,
/// and that the PvP chance of the effect is considered.
/// </summary>
/// <remarks>
/// The randomness can't be replaced, so the tests use chances of 0 and 1 only:
/// without ice resistance, the resistance check always passes.
/// </remarks>
[TestFixture]
public class ElementalEffectHitTest
{
    private const short FreezeEffectNumber = 0x39;

    private readonly List<GameServerContext> _gameContexts = [];

    /// <summary>
    /// Disposes the created game contexts.
    /// </summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        foreach (var context in this._gameContexts)
        {
            await context.DisposeAsync().ConfigureAwait(false);
        }

        this._gameContexts.Clear();
    }

    /// <summary>
    /// A missed arrow (no health and no shield damage) doesn't freeze.
    /// </summary>
    [Test]
    public async Task MissDoesNotApplyEffectAsync()
    {
        var (attacker, target, _) = await this.CreateSetupAsync().ConfigureAwait(false);
        var skillEntry = CreateIceArrowEntry(chancePvp: 1);

        var applied = await target.TryApplyElementalEffectsAsync(attacker, skillEntry, new HitInfo(0, 0, DamageAttributes.Undefined)).ConfigureAwait(false);

        Assert.That(applied, Is.False);
        Assert.That(target.MagicEffectList.ContainsEffect(FreezeEffectNumber), Is.False);
    }

    /// <summary>
    /// A blocked attack (no hit information) doesn't freeze.
    /// </summary>
    [Test]
    public async Task BlockedAttackDoesNotApplyEffectAsync()
    {
        var (attacker, target, _) = await this.CreateSetupAsync().ConfigureAwait(false);
        var skillEntry = CreateIceArrowEntry(chancePvp: 1);

        var applied = await target.TryApplyElementalEffectsAsync(attacker, skillEntry, null).ConfigureAwait(false);

        Assert.That(applied, Is.False);
        Assert.That(target.MagicEffectList.ContainsEffect(FreezeEffectNumber), Is.False);
    }

    /// <summary>
    /// A hit with health damage freezes.
    /// </summary>
    [Test]
    public async Task HitAppliesEffectAsync()
    {
        var (attacker, target, _) = await this.CreateSetupAsync().ConfigureAwait(false);
        var skillEntry = CreateIceArrowEntry(chancePvp: 1);

        var applied = await target.TryApplyElementalEffectsAsync(attacker, skillEntry, new HitInfo(10, 0, DamageAttributes.Undefined)).ConfigureAwait(false);

        Assert.That(applied, Is.True);
        Assert.That(target.MagicEffectList.ContainsEffect(FreezeEffectNumber), Is.True);
    }

    /// <summary>
    /// A hit which is fully absorbed by the shield still counts as hit and freezes.
    /// </summary>
    [Test]
    public async Task ShieldOnlyHitAppliesEffectAsync()
    {
        var (attacker, target, _) = await this.CreateSetupAsync().ConfigureAwait(false);
        var skillEntry = CreateIceArrowEntry(chancePvp: 1);

        var applied = await target.TryApplyElementalEffectsAsync(attacker, skillEntry, new HitInfo(0, 10, DamageAttributes.Undefined)).ConfigureAwait(false);

        Assert.That(applied, Is.True);
        Assert.That(target.MagicEffectList.ContainsEffect(FreezeEffectNumber), Is.True);
    }

    /// <summary>
    /// When the PvP chance of the effect fails, the result is <c>false</c>, so the client doesn't get the freeze animation,
    /// and the player isn't frozen.
    /// </summary>
    [Test]
    public async Task FailedPvpChanceReturnsFalseAsync()
    {
        var (attacker, target, _) = await this.CreateSetupAsync().ConfigureAwait(false);
        var skillEntry = CreateIceArrowEntry(chancePvp: 0);

        var applied = await target.TryApplyElementalEffectsAsync(attacker, skillEntry, new HitInfo(10, 0, DamageAttributes.Undefined)).ConfigureAwait(false);

        Assert.That(applied, Is.False);
        Assert.That(target.MagicEffectList.ContainsEffect(FreezeEffectNumber), Is.False);
    }

    /// <summary>
    /// The PvP chance doesn't affect monsters: they are frozen with the normal chance (none configured = always).
    /// </summary>
    [Test]
    public async Task PvpChanceDoesNotAffectMonstersAsync()
    {
        var (attacker, _, monster) = await this.CreateSetupAsync().ConfigureAwait(false);
        var skillEntry = CreateIceArrowEntry(chancePvp: 0);

        var applied = await monster.TryApplyElementalEffectsAsync(attacker, skillEntry, new HitInfo(10, 0, DamageAttributes.Undefined)).ConfigureAwait(false);

        Assert.That(applied, Is.True);
        Assert.That(monster.MagicEffectList.ContainsEffect(FreezeEffectNumber), Is.True);
    }

    /// <summary>
    /// A missed monster attack doesn't apply the elemental effect of the monster's skill.
    /// </summary>
    [Test]
    public async Task MonsterMissDoesNotApplyEffectAsync()
    {
        var (_, target, monster) = await this.CreateSetupAsync().ConfigureAwait(false);
        var skill = CreateIceArrowEntry(chancePvp: 1).Skill!;
        var powerUps = new (AttributeDefinition Target, IElement Boost)[] { (Stats.IsFrozen, new ConstantElement(1)) };
        var duration = new ConstantElement(7);

        var missed = await target.TryApplyElementalEffectsAsync(monster, skill, powerUps, duration, new HitInfo(0, 0, DamageAttributes.Undefined)).ConfigureAwait(false);
        Assert.That(missed, Is.False);
        Assert.That(target.MagicEffectList.ContainsEffect(FreezeEffectNumber), Is.False);

        var hit = await target.TryApplyElementalEffectsAsync(monster, skill, powerUps, duration, new HitInfo(0, 10, DamageAttributes.Undefined)).ConfigureAwait(false);
        Assert.That(hit, Is.True);
        Assert.That(target.MagicEffectList.ContainsEffect(FreezeEffectNumber), Is.True);
    }

    /// <summary>
    /// Lightning of a player pushes another player to a neighbouring tile, but not again while the push protection lasts,
    /// also not by another player.
    /// </summary>
    [Test]
    public async Task LightningPushesPlayerOncePerProtectionAsync()
    {
        var (attacker, target, _) = await this.CreateSetupAsync().ConfigureAwait(false);
        var otherAttacker = await PlayerTestHelper.CreatePlayerAsync(target.GameContext).ConfigureAwait(false);
        await PlaceOnMapAsync(target, 2.5f).ConfigureAwait(false);
        var lightning = CreateLightningEntry();
        var start = target.Position;

        await target.TryApplyElementalEffectsAsync(attacker, lightning, new HitInfo(10, 0, DamageAttributes.Undefined)).ConfigureAwait(false);
        var pushed = target.Position;
        await target.TryApplyElementalEffectsAsync(attacker, lightning, new HitInfo(10, 0, DamageAttributes.Undefined)).ConfigureAwait(false);
        await target.TryApplyElementalEffectsAsync(otherAttacker, lightning, new HitInfo(10, 0, DamageAttributes.Undefined)).ConfigureAwait(false);

        Assert.That(pushed, Is.Not.EqualTo(start), "the first hit pushes to another tile");
        Assert.That(Math.Max(Math.Abs(pushed.X - start.X), Math.Abs(pushed.Y - start.Y)), Is.EqualTo(1), "to a neighbouring tile");
        Assert.That(target.Position, Is.EqualTo(pushed), "the next hits don't push while protected");
        Assert.That(target.PlayerKnockbackImmuneUntil, Is.GreaterThan(DateTime.UtcNow.AddSeconds(2)));
    }

    /// <summary>
    /// When the push protection ran out, Lightning of a player pushes again.
    /// </summary>
    [Test]
    public async Task LightningPushesAgainAfterProtectionAsync()
    {
        var (attacker, target, _) = await this.CreateSetupAsync().ConfigureAwait(false);
        await PlaceOnMapAsync(target, 0.1f).ConfigureAwait(false);
        var lightning = CreateLightningEntry();

        var start = target.Position;
        await target.TryApplyElementalEffectsAsync(attacker, lightning, new HitInfo(10, 0, DamageAttributes.Undefined)).ConfigureAwait(false);
        var pushed = target.Position;
        await Task.Delay(TimeSpan.FromMilliseconds(250)).ConfigureAwait(false);
        await target.TryApplyElementalEffectsAsync(attacker, lightning, new HitInfo(10, 0, DamageAttributes.Undefined)).ConfigureAwait(false);

        Assert.That(pushed, Is.Not.EqualTo(start));
        Assert.That(target.Position, Is.Not.EqualTo(pushed));
    }

    /// <summary>
    /// Without a configured push protection, every Lightning hit of a player pushes.
    /// </summary>
    [Test]
    public async Task LightningPushesEveryTimeWithoutProtectionAsync()
    {
        var (attacker, target, _) = await this.CreateSetupAsync().ConfigureAwait(false);
        await PlaceOnMapAsync(target, 0).ConfigureAwait(false);
        var lightning = CreateLightningEntry();

        for (var i = 0; i < 5; i++)
        {
            var before = target.Position;
            await target.TryApplyElementalEffectsAsync(attacker, lightning, new HitInfo(10, 0, DamageAttributes.Undefined)).ConfigureAwait(false);
            Assert.That(target.Position, Is.Not.EqualTo(before), $"hit {i + 1}");
        }
    }

    /// <summary>
    /// The pushes of monsters don't start the push protection, and the protection doesn't stop them.
    /// </summary>
    [Test]
    public async Task MonsterPushesAreNotAffectedByProtectionAsync()
    {
        var (attacker, target, monster) = await this.CreateSetupAsync().ConfigureAwait(false);
        await PlaceOnMapAsync(target, 2.5f).ConfigureAwait(false);
        var lightningSkill = CreateLightningEntry().Skill!;
        var noPowerUps = Array.Empty<(AttributeDefinition Target, IElement Boost)>();

        await target.TryApplyElementalEffectsAsync(monster, lightningSkill, noPowerUps, null, new HitInfo(10, 0, DamageAttributes.Undefined)).ConfigureAwait(false);
        Assert.That(target.PlayerKnockbackImmuneUntil, Is.EqualTo(DateTime.MinValue), "a monster doesn't start the protection");

        var beforePlayer = target.Position;
        await target.TryApplyElementalEffectsAsync(attacker, CreateLightningEntry(), new HitInfo(10, 0, DamageAttributes.Undefined)).ConfigureAwait(false);
        Assert.That(target.Position, Is.Not.EqualTo(beforePlayer), "a player still pushes after a monster");

        // A monster push stays at its own tile in one of nine cases, so it's tried several times.
        var protectedPosition = target.Position;
        for (var i = 0; i < 30 && target.Position == protectedPosition; i++)
        {
            await target.TryApplyElementalEffectsAsync(monster, lightningSkill, noPowerUps, null, new HitInfo(10, 0, DamageAttributes.Undefined)).ConfigureAwait(false);
        }

        Assert.That(target.Position, Is.Not.EqualTo(protectedPosition), "a monster pushes during the protection");
    }

    private static async ValueTask PlaceOnMapAsync(Player player, float knockbackImmunitySeconds)
    {
        player.Attributes!.AddElement(new SimpleElement(knockbackImmunitySeconds, AggregateType.AddRaw), Stats.PlayerKnockbackImmunitySeconds);
        var map = (await player.GameContext.GetMapAsync(0).ConfigureAwait(false))!;
        player.Position = new Point(120, 120);
        if (player.CurrentMap != map)
        {
            player.SetCurrentMapSilently(map);
        }

        await map.AddAsync(player).ConfigureAwait(false);
    }

    private static BasicModel.SkillEntry CreateLightningEntry()
    {
        var skill = new BasicModel.Skill
        {
            Number = 3,
            ElementalModifierTarget = Stats.LightningResistance,
        };

        return new BasicModel.SkillEntry { Skill = skill };
    }

    private static BasicModel.SkillEntry CreateIceArrowEntry(float chancePvp)
    {
        var effect = new BasicModel.MagicEffectDefinition
        {
            Number = FreezeEffectNumber,
            Duration = new BasicModel.PowerUpDefinitionValue { ConstantValue = { Value = 7 } },
            ChancePvp = new BasicModel.PowerUpDefinitionValue { ConstantValue = { Value = chancePvp } },
        };
        effect.PowerUpDefinitions.Add(new BasicModel.PowerUpDefinition
        {
            TargetAttribute = Stats.IsFrozen,
            Boost = new BasicModel.PowerUpDefinitionValue { ConstantValue = { Value = 1 } },
        });

        var skill = new BasicModel.Skill
        {
            Number = 51,
            ElementalModifierTarget = Stats.IceResistance,
            MagicEffectDef = effect,
        };

        return new BasicModel.SkillEntry { Skill = skill };
    }

    private async ValueTask<(Player Attacker, Player Target, Monster Monster)> CreateSetupAsync()
    {
        var gameContext = this.CreateGameServerContext();
        var attacker = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        var target = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        target.IsAlive = true;
        var map = await gameContext.GetMapAsync(0).ConfigureAwait(false);

        // A unique id, because the attributes of monster definitions are cached by their id.
        var monsterDefinition = new BasicModel.MonsterDefinition { Id = Guid.NewGuid(), Number = 1, Designation = "Test monster" };
        var spawnArea = new MonsterSpawnArea
        {
            MonsterDefinition = monsterDefinition,
            GameMap = map!.Definition,
            X1 = 100,
            Y1 = 110,
            X2 = 100,
            Y2 = 110,
            Quantity = 1,
            SpawnTrigger = SpawnTrigger.Automatic,
            MaximumHealthOverride = 100,
        };
        var monster = new Monster(spawnArea, monsterDefinition, map, NullDropGenerator.Instance, new Mock<INpcIntelligence>().Object, gameContext.PlugInManager, gameContext.PathFinderPool);
        monster.Initialize();
        await map.AddAsync(monster).ConfigureAwait(false);
        Assert.That(monster.IsAlive, Is.True);
        return (attacker, target, monster);
    }

    private GameServerContext CreateGameServerContext()
    {
        var gameConfiguration = PlayerTestHelper.CreateGameConfiguration();
        var plugInManager = GameContextTestHelper.CreatePlugInManager();
        var mapInitializer = new MapInitializer(gameConfiguration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var gameServerContext = new GameServerContext(
            new BasicModel.GameServerDefinition
            {
                ServerID = 1,
                GameConfiguration = gameConfiguration,
                ServerConfiguration = new BasicModel.GameServerConfiguration(),
            },
            new Mock<IGuildServer>().Object,
            new Mock<IEventPublisher>().Object,
            new Mock<ILoginServer>().Object,
            new Mock<IFriendServer>().Object,
            new InMemoryPersistenceContextProvider(),
            mapInitializer,
            NullLoggerFactory.Instance,
            plugInManager,
            NullDropGenerator.Instance,
            new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = gameServerContext.PlugInManager;
        mapInitializer.PathFinderPool = gameServerContext.PathFinderPool;

        // Nothing should run in the background, which could affect other tests.
        gameServerContext.StopPeriodicTasks();
        this._gameContexts.Add(gameServerContext);
        return gameServerContext;
    }
}
