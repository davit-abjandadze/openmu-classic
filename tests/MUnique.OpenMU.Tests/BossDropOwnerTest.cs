// <copyright file="BossDropOwnerTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests that the drop of a boss belongs to the player or party who dealt the most damage to it, instead of who made the last hit.
/// </summary>
[TestFixture]
public class BossDropOwnerTest
{
    private const short BossNumber = 38;
    private const short NormalMonsterNumber = 1;
    private const int Health = 100_000;

    private IGameContext _gameContext = null!;
    private RecordingPlugIn _drops = null!;

    /// <summary>
    /// Creates the game with one configured boss.
    /// </summary>
    [SetUp]
    public void CreateGame()
    {
        this._gameContext = GameContextTestHelper.CreateGameContext();
        this._drops = new RecordingPlugIn();
        this._gameContext.PlugInManager.RegisterPlugInAtPlugInPoint<IMonsterItemDroppedPlugIn>(this._drops);
        var configuration = new BossResetDamageConfiguration();
        configuration.Bosses.Clear();
        configuration.Bosses.Add(new BossResetDamageBoss { MonsterNumber = BossNumber });
        if (this._gameContext.FeaturePlugIns.GetPlugIn<BossResetDamagePlugIn>() is { } plugIn)
        {
            plugIn.Configuration = configuration;
        }
        else
        {
            this._gameContext.FeaturePlugIns.AddPlugIn(new BossResetDamagePlugIn { Configuration = configuration }, true);
        }
    }

    /// <summary>
    /// Tests that somebody who only makes the last hit doesn't get the drop of a boss, but the one of a normal monster.
    /// </summary>
    /// <param name="monsterNumber">The number of the monster.</param>
    /// <param name="fighterOwnsDrop">If set to <c>true</c>, the drop belongs to who fought it; otherwise, to who made the last hit.</param>
    [TestCase(BossNumber, true)]
    [TestCase(NormalMonsterNumber, false)]
    public async Task LastHitDoesNotTakeTheDropOfABossAsync(short monsterNumber, bool fighterOwnsDrop)
    {
        var fighter = await this.CreatePlayerAsync("Fighter").ConfigureAwait(false);
        var stranger = await this.CreatePlayerAsync("Stranger").ConfigureAwait(false);
        var monster = await this.CreateMonsterAsync(monsterNumber).ConfigureAwait(false);

        await monster.ReflectDamageAsync(stranger, 1_000).ConfigureAwait(false);
        await monster.ReflectDamageAsync(fighter, 90_000).ConfigureAwait(false);
        await monster.ReflectDamageAsync(stranger, 1_000_000).ConfigureAwait(false); // Only the remaining 9,000 count.

        var drop = await this.GetDropAsync().ConfigureAwait(false);
        Assert.That(drop.IsPlayerAnOwner(fighter), Is.EqualTo(fighterOwnsDrop));
        Assert.That(drop.IsPlayerAnOwner(stranger), Is.EqualTo(!fighterOwnsDrop));
    }

    /// <summary>
    /// Tests that the drop belongs to who made the last hit, if nobody dealt more damage.
    /// </summary>
    /// <param name="damageOfOther">The damage of the other player.</param>
    [TestCase(1_000)]
    [TestCase(50_000)]
    public async Task KillerWithMostDamageKeepsTheDropAsync(int damageOfOther)
    {
        var other = await this.CreatePlayerAsync("Other").ConfigureAwait(false);
        var killer = await this.CreatePlayerAsync("Killer").ConfigureAwait(false);
        var boss = await this.CreateMonsterAsync(BossNumber).ConfigureAwait(false);

        await boss.ReflectDamageAsync(other, (uint)damageOfOther).ConfigureAwait(false);
        await boss.ReflectDamageAsync(killer, Health).ConfigureAwait(false);

        var drop = await this.GetDropAsync().ConfigureAwait(false);
        Assert.That(drop.IsPlayerAnOwner(killer), Is.True);
        Assert.That(drop.IsPlayerAnOwner(other), Is.False);
    }

    /// <summary>
    /// Tests that the damage of the members of a party counts together, and that the drop belongs to all of them.
    /// </summary>
    [Test]
    public async Task DamageOfPartyCountsTogetherAsync()
    {
        var first = await this.CreatePlayerAsync("First").ConfigureAwait(false);
        var second = await this.CreatePlayerAsync("Second").ConfigureAwait(false);
        var single = await this.CreatePlayerAsync("Single").ConfigureAwait(false);
        var party = new Party(new PartyManager(5, new NullLogger<Party>()), 5, new NullLogger<Party>());
        await party.AddAsync(first).ConfigureAwait(false);
        await party.AddAsync(second).ConfigureAwait(false);
        var boss = await this.CreateMonsterAsync(BossNumber).ConfigureAwait(false);

        await boss.ReflectDamageAsync(first, 30_000).ConfigureAwait(false);
        await boss.ReflectDamageAsync(second, 30_000).ConfigureAwait(false);
        await boss.ReflectDamageAsync(single, 40_000).ConfigureAwait(false);

        var drop = await this.GetDropAsync().ConfigureAwait(false);
        Assert.That(drop.IsPlayerAnOwner(first), Is.True);
        Assert.That(drop.IsPlayerAnOwner(second), Is.True);
        Assert.That(drop.IsPlayerAnOwner(single), Is.False);
    }

    /// <summary>
    /// Tests that the drop doesn't belong to somebody who left the game or the map, but to who is still there.
    /// </summary>
    /// <param name="leavesGame">If set to <c>true</c>, the player leaves the game; otherwise, only the map.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async Task WhoLeftDoesNotOwnTheDropAsync(bool leavesGame)
    {
        var fighter = await this.CreatePlayerAsync("Fighter").ConfigureAwait(false);
        var killer = await this.CreatePlayerAsync("Killer").ConfigureAwait(false);
        var boss = await this.CreateMonsterAsync(BossNumber).ConfigureAwait(false);

        await boss.ReflectDamageAsync(fighter, 90_000).ConfigureAwait(false);
        if (leavesGame)
        {
            ((GameContext)this._gameContext).PlayersByCharacterName.TryRemove("Fighter", out _);
        }
        else
        {
            fighter.SetCurrentMapSilently(null);
        }

        await boss.ReflectDamageAsync(killer, Health).ConfigureAwait(false);

        Assert.That((await this.GetDropAsync().ConfigureAwait(false)).IsPlayerAnOwner(killer), Is.True);
    }

    /// <summary>
    /// Tests that the damage still counts when the player lost the connection during the fight and came back.
    /// </summary>
    [Test]
    public async Task DamageCountsAfterReconnectAsync()
    {
        var fighter = await this.CreatePlayerAsync("Fighter").ConfigureAwait(false);
        var killer = await this.CreatePlayerAsync("Killer").ConfigureAwait(false);
        var boss = await this.CreateMonsterAsync(BossNumber).ConfigureAwait(false);

        await boss.ReflectDamageAsync(fighter, 90_000).ConfigureAwait(false);
        ((GameContext)this._gameContext).PlayersByCharacterName.TryRemove("Fighter", out _);
        var fighterAgain = await this.CreatePlayerAsync("Fighter").ConfigureAwait(false);
        await boss.ReflectDamageAsync(killer, Health).ConfigureAwait(false);

        var drop = await this.GetDropAsync().ConfigureAwait(false);
        Assert.That(drop.IsPlayerAnOwner(fighterAgain), Is.True);
        Assert.That(drop.IsPlayerAnOwner(killer), Is.False);
    }

    /// <summary>
    /// Tests that the damage of the previous life of the boss doesn't count after its respawn.
    /// </summary>
    [Test]
    public async Task DamageIsForgottenAfterRespawnAsync()
    {
        var first = await this.CreatePlayerAsync("First").ConfigureAwait(false);
        var second = await this.CreatePlayerAsync("Second").ConfigureAwait(false);
        var third = await this.CreatePlayerAsync("Third").ConfigureAwait(false);
        var boss = await this.CreateMonsterAsync(BossNumber).ConfigureAwait(false);

        await boss.ReflectDamageAsync(first, Health).ConfigureAwait(false);
        await this.GetDropAsync().ConfigureAwait(false);
        this._drops.Drops.Clear();
        boss.Initialize();
        await boss.ReflectDamageAsync(second, 60_000).ConfigureAwait(false);
        await boss.ReflectDamageAsync(third, Health).ConfigureAwait(false);

        var drop = await this.GetDropAsync().ConfigureAwait(false);
        Assert.That(drop.IsPlayerAnOwner(second), Is.True);
        Assert.That(drop.IsPlayerAnOwner(first), Is.False);
        Assert.That(drop.IsPlayerAnOwner(third), Is.False);
    }

    /// <summary>
    /// Tests that the part of the damage which comes from the <see cref="PveBuffPlugIn"/> doesn't count: its owner gets the drop
    /// only with more damage of the own.
    /// </summary>
    /// <param name="difference">The damage of the rival, compared to the damage which the owner of the buff would have dealt without it.</param>
    /// <param name="rivalOwnsDrop">If set to <c>true</c>, the drop belongs to the rival; otherwise, to the owner of the buff.</param>
    [TestCase(1, true)]
    [TestCase(-1, false)]
    public async Task PaidDamageDoesNotCountAsync(int difference, bool rivalOwnsDrop)
    {
        this._gameContext.FeaturePlugIns.AddPlugIn(new PveBuffPlugIn(), true);
        var buyer = await this.CreatePlayerAsync("Buyer").ConfigureAwait(false);
        var rival = await this.CreatePlayerAsync("Rival").ConfigureAwait(false);
        var killer = await this.CreatePlayerAsync("Killer").ConfigureAwait(false);
        var boss = await this.CreateMonsterAsync(BossNumber).ConfigureAwait(false);
        buyer.Attributes!.AddElement(new ConstantElement(1), PveBuffPlugIn.Status);
        buyer.Attributes.AddElement(new ConstantElement(1000), Stats.AttackRatePvm);
        buyer.Attributes.AddElement(new ConstantElement(1000), Stats.MinimumPhysBaseDmg);
        buyer.Attributes.AddElement(new ConstantElement(1200), Stats.MaximumPhysBaseDmg);

        uint ownDamage = 0;
        for (var i = 0; i < 1_000 && ownDamage < 30_000; i++)
        {
            ownDamage += (await boss.AttackByAsync(buyer, null, false).ConfigureAwait(false))?.OwnDamage ?? 0;
        }

        Assert.That(ownDamage, Is.GreaterThanOrEqualTo(30_000));
        Assert.That(Health - boss.Health, Is.EqualTo(ownDamage * new PveBuffConfiguration().DealtDamageFactor).Within(1).Percent);
        await boss.ReflectDamageAsync(rival, (uint)(ownDamage + difference)).ConfigureAwait(false);
        Assert.That(boss.Health, Is.InRange(1, 39_000));
        await boss.ReflectDamageAsync(killer, Health).ConfigureAwait(false);

        var drop = await this.GetDropAsync().ConfigureAwait(false);
        Assert.That(drop.IsPlayerAnOwner(rival), Is.EqualTo(rivalOwnsDrop));
        Assert.That(drop.IsPlayerAnOwner(buyer), Is.EqualTo(!rivalOwnsDrop));
    }

    private async ValueTask<Player> CreatePlayerAsync(string name)
    {
        var character = PlayerTestHelper.CreateCharacter(this._gameContext);
        character.Name = name;
        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameContext, character).ConfigureAwait(false);
        player.SetCurrentMapSilently(await this._gameContext.GetMapAsync(0).ConfigureAwait(false));
        ((GameContext)this._gameContext).PlayersByCharacterName[name] = player;
        return player;
    }

    private async ValueTask<DroppedItem> GetDropAsync()
    {
        // The drop happens delayed, after the death animation.
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (this._drops.Drops.IsEmpty && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50).ConfigureAwait(false);
        }

        return this._drops.Drops.Single();
    }

    private async ValueTask<Monster> CreateMonsterAsync(short number)
    {
        var dropGenerator = new Mock<IDropGenerator>();
        dropGenerator.Setup(g => g.GenerateItemDropsAsync(It.IsAny<MonsterDefinition>(), It.IsAny<int>(), It.IsAny<Player>()))
            .Returns(() => ValueTask.FromResult<(IEnumerable<Item> Items, uint? Money)>((new[] { new BasicModel.Item { Definition = new BasicModel.ItemDefinition() } }, null)));

        // A unique id, because the attributes of monster definitions are cached by their id.
        var definition = new BasicModel.MonsterDefinition { Id = Guid.NewGuid(), Number = number, ObjectKind = NpcObjectKind.Monster };
        definition.Attributes.Add(new BasicModel.MonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = Health });
        var map = (await this._gameContext.GetMapAsync(0).ConfigureAwait(false))!;
        var spawnArea = new BasicModel.MonsterSpawnArea { MonsterDefinition = definition, GameMap = map.Definition, X1 = 100, Y1 = 100, X2 = 100, Y2 = 100, Quantity = 1 };
        var monster = new Monster(spawnArea, definition, map, dropGenerator.Object, new Mock<INpcIntelligence>().Object, this._gameContext.PlugInManager, this._gameContext.PathFinderPool);
        monster.Initialize();
        await map.AddAsync(monster).ConfigureAwait(false);
        return monster;
    }

    [Guid("5E0B7C52-3C0F-4B0A-9C35-6B8A0F5D7E11")]
    private sealed class RecordingPlugIn : IMonsterItemDroppedPlugIn
    {
        public ConcurrentBag<DroppedItem> Drops { get; } = new();

        public ValueTask MonsterItemDroppedAsync(AttackableNpcBase monster, Player killer, DroppedItem droppedItem)
        {
            this.Drops.Add(droppedItem);
            return ValueTask.CompletedTask;
        }
    }
}
