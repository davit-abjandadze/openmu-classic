// <copyright file="PveBuffPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Runtime.CompilerServices;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.GameServer.RemoteView.World;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests for the <see cref="PveBuffPlugIn"/>.
/// </summary>
[TestFixture]
public class PveBuffPlugInTest
{
    private const short MonsterNumber = 304;

    /// <summary>A valid grant is applied to the attributes of the player like this, too.</summary>
    private static readonly ConstantElement GrantedStatus = new(1);

    /// <summary>The buff changes the hits on and of a monster by its factors, and a hit deals at least 1 damage.</summary>
    /// <param name="damage">The damage of the hit.</param>
    /// <param name="dealt">The expected damage to the monster.</param>
    /// <param name="taken">The expected damage of the monster.</param>
    [TestCase(1_000, 2_000, 800)]
    [TestCase(1, 2, 1)]
    [TestCase(0, 0, 0)]
    public async Task FactorsApplyAgainstMonstersAsync(int damage, int dealt, int taken)
    {
        var (player, monster) = await CreateSetupAsync().ConfigureAwait(false);

        Assert.That(PveBuffPlugIn.GetDealtDamage(player, monster, damage), Is.EqualTo(dealt));
        Assert.That(PveBuffPlugIn.GetTakenDamage(player, monster, damage), Is.EqualTo(taken));
    }

    /// <summary>The defense of the player against a monster is doubled, but not the one of the monster.</summary>
    [Test]
    public async Task DefenseCountsOnlyForThePlayerAsync()
    {
        var (player, monster) = await CreateSetupAsync().ConfigureAwait(false);

        Assert.That(PveBuffPlugIn.GetDefense(player, monster, 300), Is.EqualTo(600));
        Assert.That(PveBuffPlugIn.GetDefense(player, monster, 0), Is.Zero);
        Assert.That(PveBuffPlugIn.GetDefense(monster, player, 300), Is.EqualTo(300));
    }

    /// <summary>The factors come from the configuration of the plugin.</summary>
    [Test]
    public async Task FactorsAreConfigurableAsync()
    {
        var (player, monster) = await CreateSetupAsync(configuration: new PveBuffConfiguration { DealtDamageFactor = 1.5f, TakenDamageFactor = 0.5f, DefenseFactor = 1.2f }).ConfigureAwait(false);

        Assert.That(PveBuffPlugIn.GetDealtDamage(player, monster, 1_000), Is.EqualTo(1_500));
        Assert.That(PveBuffPlugIn.GetTakenDamage(player, monster, 1_000), Is.EqualTo(500));
        Assert.That(PveBuffPlugIn.GetDefense(player, monster, 1_000), Is.EqualTo(1_200));
    }

    /// <summary>Nothing changes without the status, without the plugin and in a mini game, whose players compete.</summary>
    /// <param name="hasStatus">If set to <c>true</c>, the account has the status.</param>
    /// <param name="hasPlugIn">If set to <c>true</c>, the plugin is active.</param>
    /// <param name="isInMiniGame">If set to <c>true</c>, the player is in a mini game.</param>
    [TestCase(false, true, false)]
    [TestCase(true, false, false)]
    [TestCase(true, true, true)]
    public async Task BuffRestsAsync(bool hasStatus, bool hasPlugIn, bool isInMiniGame)
    {
        var (player, monster) = await CreateSetupAsync(hasStatus, hasPlugIn).ConfigureAwait(false);
        if (isInMiniGame)
        {
            player.CurrentMiniGame = (MiniGameContext)RuntimeHelpers.GetUninitializedObject(typeof(MiniGameContext));
        }

        Assert.That(PveBuffPlugIn.GetDealtDamage(player, monster, 1_000), Is.EqualTo(1_000));
        Assert.That(PveBuffPlugIn.GetTakenDamage(player, monster, 1_000), Is.EqualTo(1_000));
        Assert.That(PveBuffPlugIn.GetDefense(player, monster, 1_000), Is.EqualTo(1_000));
    }

    /// <summary>The buff never changes a fight between players, also not with a summoned monster of one of them.</summary>
    [Test]
    public async Task FightsBetweenPlayersStayAsync()
    {
        var (player, _) = await CreateSetupAsync().ConfigureAwait(false);
        var opponent = await CreateOpponentAsync(player).ConfigureAwait(false);
        var summoned = await CreateMonsterAsync(player, new SummonedMonsterIntelligence(opponent)).ConfigureAwait(false);

        foreach (var target in new IAttackable[] { opponent, summoned })
        {
            Assert.That(PveBuffPlugIn.GetDealtDamage(player, target, 1_000), Is.EqualTo(1_000));
            Assert.That(PveBuffPlugIn.GetTakenDamage(player, (IAttacker)target, 1_000), Is.EqualTo(1_000));
            Assert.That(PveBuffPlugIn.GetDefense(player, (IAttacker)target, 1_000), Is.EqualTo(1_000));
        }

        var dealt = await AverageHitAsync(player, opponent).ConfigureAwait(false);
        var taken = await AverageHitAsync(opponent, player).ConfigureAwait(false);
        player.Attributes!.RemoveElement(GrantedStatus, PveBuffPlugIn.Status);
        Assert.That(dealt.Damage, Is.EqualTo((await AverageHitAsync(player, opponent).ConfigureAwait(false)).Damage).Within(3).Percent);
        Assert.That(taken.Damage, Is.EqualTo((await AverageHitAsync(opponent, player).ConfigureAwait(false)).Damage).Within(3).Percent);
    }

    /// <summary>The calculated hits have the bonus, and know the damage without it.</summary>
    [Test]
    public async Task CalculatedHitsAsync()
    {
        var (player, monster) = await CreateSetupAsync().ConfigureAwait(false);
        var with = await AverageHitAsync(player, monster).ConfigureAwait(false);
        var takenWith = await AverageHitAsync(monster, player).ConfigureAwait(false);
        player.Attributes!.RemoveElement(GrantedStatus, PveBuffPlugIn.Status);
        var without = await AverageHitAsync(player, monster).ConfigureAwait(false);
        var takenWithout = await AverageHitAsync(monster, player).ConfigureAwait(false);

        Assert.That(with.Damage / without.Damage, Is.EqualTo(2).Within(0.05));
        Assert.That(with.OwnDamage / without.Damage, Is.EqualTo(1).Within(0.03));
        Assert.That(without.OwnDamage, Is.Null);
        Assert.That(takenWith.Damage / takenWithout.Damage, Is.EqualTo(0.8).Within(0.03));
        Assert.That(takenWith.OwnDamage, Is.Null);
    }

    /// <summary>
    /// The doubled defense is subtracted from the hits of a monster, before the factor of the taken damage. A fight against another
    /// player keeps the defense.
    /// </summary>
    [Test]
    public async Task CalculatedHitsWithDefenseAsync()
    {
        const int defense = 400;
        var (player, monster) = await CreateSetupAsync().ConfigureAwait(false);
        var opponent = await CreateOpponentAsync(player).ConfigureAwait(false);
        var undefended = (await AverageHitAsync(monster, player).ConfigureAwait(false)).Damage / 0.8;
        player.Attributes!.AddElement(new ConstantElement(1), Stats.DefenseDecrement);
        player.Attributes.AddElement(new ConstantElement(defense), Stats.DefensePvm);
        player.Attributes.AddElement(new ConstantElement(defense), Stats.DefensePvp);

        var with = await AverageHitAsync(monster, player).ConfigureAwait(false);
        var pvpWith = await AverageHitAsync(opponent, player).ConfigureAwait(false);
        player.Attributes.RemoveElement(GrantedStatus, PveBuffPlugIn.Status);
        var without = await AverageHitAsync(monster, player).ConfigureAwait(false);
        var pvpWithout = await AverageHitAsync(opponent, player).ConfigureAwait(false);

        Assert.That(without.Damage, Is.EqualTo(undefended - defense).Within(5).Percent);
        Assert.That(with.Damage, Is.EqualTo((undefended - (2 * defense)) * 0.8).Within(5).Percent);
        Assert.That(pvpWith.Damage, Is.EqualTo(pvpWithout.Damage).Within(3).Percent);
    }

    /// <summary>
    /// The maximum damage to a boss applies with the buff, too, and its owner gets as much for the drop as without the buff:
    /// neither more, nor less because the bonus uses up the limit of the skill use earlier.
    /// </summary>
    [Test]
    public void BossLimitCountsForBoth()
    {
        var skillUse = new BossSkillUse(8_000, 0.4f);

        Assert.That(skillUse.Take(1, 7_200, 3_600), Is.EqualTo((7_200, 3_600)));
        Assert.That(skillUse.Take(1, 6_000, 3_000), Is.EqualTo((800, 1_200)));
        Assert.That(skillUse.Take(1, 6_000, 3_000), Is.EqualTo((0, 1_200)));
        Assert.That(skillUse.Take(1, 6_000, 3_000), Is.EqualTo((0, 1_200)));
        Assert.That(skillUse.Take(1, 6_000, 3_000), Is.EqualTo((0, 800)));
        Assert.That(skillUse.Take(1, 6_000, 3_000), Is.EqualTo((0, 0)));
    }

    /// <summary>What the buff adds to a hit on a boss takes its health.</summary>
    [Test]
    public async Task BossLosesTheBonusAsHealthAsync()
    {
        var (player, boss) = await CreateSetupAsync().ConfigureAwait(false);
        var bosses = new BossResetDamageConfiguration();
        bosses.Bosses.Clear();
        bosses.Bosses.Add(new BossResetDamageBoss { MonsterNumber = MonsterNumber, MapNumber = 0 });
        player.GameContext.FeaturePlugIns.AddPlugIn(new BossResetDamagePlugIn { Configuration = bosses }, true);
        var health = boss.Health;
        uint own = 0;
        for (var i = 0; i < 100; i++)
        {
            own += (await boss.AttackByAsync(player, null, false).ConfigureAwait(false))?.OwnDamage ?? 0;
        }

        Assert.That(own, Is.GreaterThan(10_000));
        Assert.That((health - boss.Health) / (double)own, Is.EqualTo(2).Within(0.01));
    }

    /// <summary>The icon lasts as long as the status, has no strength of its own and is only for the owner.</summary>
    /// <param name="days">The days of the status; <c>null</c>, if it doesn't end.</param>
    /// <param name="hasTime">If set to <c>true</c>, the client shows the remaining time. It can't show more than 49 days.</param>
    [TestCase(7, true)]
    [TestCase(30, true)]
    [TestCase(90, false)]
    [TestCase(null, false)]
    public async Task IconAsync(int? days, bool hasTime)
    {
        var (player, _) = await CreateSetupAsync().ConfigureAwait(false);
        SetGrant(player, days is { } count ? DateTime.UtcNow.AddDays(count) : null);

        await GetPlugIn(player).ObjectAddedToMapAsync(player.CurrentMap!, player).ConfigureAwait(false);
        await GetPlugIn(player).ObjectAddedToMapAsync(player.CurrentMap!, player).ConfigureAwait(false);

        Assert.That(player.MagicEffectList.TryGetEffect(PveBuffPlugIn.EffectNumber, out var effect), Is.True);
        Assert.That(effect!.TimeLeft.TotalDays, Is.EqualTo(hasTime ? days : 49).Within(0.1));
        Assert.That(effect.Definition.SendDuration, Is.EqualTo(hasTime));
        Assert.That(effect.PowerUpElements, Is.Empty);
        Assert.That(effect.Definition.InformObservers, Is.False);
        Assert.That(effect.Definition.StopByDeath, Is.False);
    }

    /// <summary>The client forgets the icon when the character revives, so it's sent again with the time which is left.</summary>
    [Test]
    public async Task IconIsShownAgainAfterRespawnAsync()
    {
        var (player, _) = await CreateSetupAsync().ConfigureAwait(false);
        var view = Mock.Get(player.ViewPlugIns.GetPlugIn<IActivateMagicEffectPlugIn>()!);
        SetGrant(player, DateTime.UtcNow.AddDays(7));
        await GetPlugIn(player).ObjectAddedToMapAsync(player.CurrentMap!, player).ConfigureAwait(false);
        SetGrant(player, DateTime.UtcNow.AddDays(3));

        await player.MagicEffectList.ClearEffectsAfterDeathAsync().ConfigureAwait(false);
        await GetPlugIn(player).ObjectAddedToMapAsync(player.CurrentMap!, player).ConfigureAwait(false);

        view.Verify(v => v.ActivateMagicEffectAsync(It.Is<MagicEffect>(e => e.Id == PveBuffPlugIn.EffectNumber), player), Times.Exactly(2));
        Assert.That(player.MagicEffectList.TryGetEffect(PveBuffPlugIn.EffectNumber, out var effect), Is.True);
        Assert.That(effect!.TimeLeft.TotalDays, Is.EqualTo(3).Within(0.1));
    }

    /// <summary>There is no icon without a valid status.</summary>
    /// <param name="hasExpiredGrant">If set to <c>true</c>, the account had the status before.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async Task NoIconWithoutStatusAsync(bool hasExpiredGrant)
    {
        var (player, _) = await CreateSetupAsync(false).ConfigureAwait(false);
        if (hasExpiredGrant)
        {
            SetGrant(player, DateTime.UtcNow.AddMinutes(-1));
        }

        await GetPlugIn(player).ObjectAddedToMapAsync(player.CurrentMap!, player).ConfigureAwait(false);

        Assert.That(player.MagicEffectList.TryGetEffect(PveBuffPlugIn.EffectNumber, out _), Is.False);
    }

    /// <summary>The client gets the remaining time together with the icon, because otherwise it would show the one of its item.</summary>
    [Test]
    public async Task ClientGetsTheRemainingTimeAsync()
    {
        var (source, _) = await CreateSetupAsync().ConfigureAwait(false);
        SetGrant(source, DateTime.UtcNow.AddDays(7));
        await GetPlugIn(source).ObjectAddedToMapAsync(source.CurrentMap!, source).ConfigureAwait(false);
        source.MagicEffectList.TryGetEffect(PveBuffPlugIn.EffectNumber, out var effect);
        var (player, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer();

        var view = new DeActivateMagicEffectPlugIn(player);
        await view.ActivateMagicEffectAsync(effect!, player).ConfigureAwait(false);

        Assert.That(output.Length, Is.EqualTo(EffectItemConsumption.Length));
        var packet = (EffectItemConsumption)output.ToArray().AsMemory();
        Assert.That(packet.Action, Is.EqualTo(EffectItemConsumption.EffectAction.Add));
        Assert.That(packet.MagicEffectNumber, Is.EqualTo(PveBuffPlugIn.EffectNumber));
        Assert.That(packet.RemainingSeconds, Is.EqualTo((uint)TimeSpan.FromDays(7).TotalSeconds).Within(60));
    }

    private static PveBuffPlugIn GetPlugIn(Player player) => player.GameContext.FeaturePlugIns.GetPlugIn<PveBuffPlugIn>()!;

    private static void SetGrant(Player player, DateTime? validUntil)
        => Mock.Get(player.Account!).Setup(a => a.AttributeGrants).Returns([new BasicModel.AccountAttributeGrant { Attribute = PveBuffPlugIn.Status, Value = 1, ValidUntil = validUntil }]);

    private static async Task<(double Damage, double? OwnDamage)> AverageHitAsync(IAttacker attacker, IAttackable target)
    {
        double total = 0;
        double? own = null;
        var hits = 0;
        for (var i = 0; i < 4_000; i++)
        {
            var hit = await attacker.CalculateDamageAsync(target, null, false).ConfigureAwait(false);
            if (hit.TotalDamage > 0)
            {
                total += hit.TotalDamage;
                own = hit.OwnDamage is { } ownDamage ? (own ?? 0) + ownDamage : own;
                hits++;
            }
        }

        Assert.That(hits, Is.GreaterThan(100));
        return (total / hits, own / hits);
    }

    private static async Task<(Player Player, Monster Monster)> CreateSetupAsync(bool hasStatus = true, bool hasPlugIn = true, PveBuffConfiguration? configuration = null)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        AddDamage(player);
        if (hasStatus)
        {
            player.Attributes!.AddElement(GrantedStatus, PveBuffPlugIn.Status);
        }

        if (hasPlugIn)
        {
            player.GameContext.FeaturePlugIns.AddPlugIn(new PveBuffPlugIn { Configuration = configuration }, true);
        }

        var monster = await CreateMonsterAsync(player, new Mock<INpcIntelligence>().Object).ConfigureAwait(false);
        player.CurrentMap = monster.CurrentMap;
        return (player, monster);
    }

    private static async Task<Player> CreateOpponentAsync(Player player)
    {
        var opponent = await PlayerTestHelper.CreatePlayerAsync(player.GameContext).ConfigureAwait(false);
        AddDamage(opponent);
        return opponent;
    }

    private static void AddDamage(Player player)
    {
        foreach (var (attribute, value) in new[] { (Stats.AttackRatePvm, 1000f), (Stats.AttackRatePvp, 1000), (Stats.MinimumPhysBaseDmg, 1000), (Stats.MaximumPhysBaseDmg, 1200) })
        {
            player.Attributes!.AddElement(new ConstantElement(value), attribute);
        }
    }

    private static async Task<Monster> CreateMonsterAsync(Player player, INpcIntelligence intelligence)
    {
        var map = (await player.GameContext.GetMapAsync(0).ConfigureAwait(false))!;

        // A unique id, because the attributes of monster definitions are cached by their id.
        var definition = new BasicModel.MonsterDefinition { Id = Guid.NewGuid(), Number = MonsterNumber, Designation = "Witch Queen" };
        foreach (var (attribute, value) in new[] { (Stats.AttackRatePvm, 1000f), (Stats.MinimumPhysBaseDmg, 1000), (Stats.MaximumPhysBaseDmg, 1200) })
        {
            definition.Attributes.Add(new BasicModel.MonsterAttribute { AttributeDefinition = attribute, Value = value });
        }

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
            MaximumHealthOverride = 10_000_000,
        };
        var monster = new Monster(spawnArea, definition, map, NullDropGenerator.Instance, intelligence, player.GameContext.PlugInManager, player.GameContext.PathFinderPool);
        monster.Initialize();
        return monster;
    }
}
