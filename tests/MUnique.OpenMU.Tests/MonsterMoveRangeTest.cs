// <copyright file="MonsterMoveRangeTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.Pathfinding;
using MonsterAttribute = MUnique.OpenMU.Persistence.BasicModel.MonsterAttribute;
using MonsterDefinition = MUnique.OpenMU.Persistence.BasicModel.MonsterDefinition;

/// <summary>
/// Tests for the effect of <see cref="DataModel.Configuration.MonsterDefinition.MoveRange"/> on a <see cref="Monster"/>
/// with the <see cref="BasicMonsterIntelligence"/>.
/// </summary>
[TestFixture]
public class MonsterMoveRangeTest
{
    private const byte ViewRange = 5;

    private static readonly Point Start = new(100, 100);

    /// <summary>
    /// Tests that a monster walks around while a player watches it from outside of its view range, but only when it has a move range.
    /// </summary>
    /// <param name="moveRange">The move range.</param>
    /// <param name="isMoving">If set to <c>true</c>, the monster is expected to leave its place.</param>
    [TestCase(0, false)]
    [TestCase(1, true)]
    public async Task WalksAroundOnlyWithMoveRangeAsync(byte moveRange, bool isMoving)
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        var monster = await CreateMonsterAsync(gameContext, moveRange).ConfigureAwait(false);
        await CreateObservingPlayerAsync(gameContext, monster, new Point(110, 100)).ConfigureAwait(false);

        var hasMoved = await WaitUntilAsync(() => monster.Position != Start, 1500).ConfigureAwait(false);

        Assert.That(hasMoved, Is.EqualTo(isMoving));
    }

    /// <summary>
    /// Tests that a monster without a move range still walks to a player in its view range, until it can attack.
    /// </summary>
    [Test]
    public async Task WalksToPlayerWithoutMoveRangeAsync()
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        var monster = await CreateMonsterAsync(gameContext, 0).ConfigureAwait(false);
        var player = await CreateObservingPlayerAsync(gameContext, monster, new Point(104, 100)).ConfigureAwait(false);

        var hasReached = await WaitUntilAsync(() => player.IsInRange(monster.Position, 1), 5000).ConfigureAwait(false);

        Assert.That(hasReached, Is.True, $"The monster stands at {monster.Position}.");
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition, int timeoutMilliseconds)
    {
        var end = Environment.TickCount64 + timeoutMilliseconds;
        while (!condition())
        {
            if (Environment.TickCount64 > end)
            {
                return false;
            }

            await Task.Delay(10).ConfigureAwait(false);
        }

        return true;
    }

    private static async ValueTask<Monster> CreateMonsterAsync(IGameContext gameContext, byte moveRange)
    {
        var map = await gameContext.GetMapAsync(0).ConfigureAwait(false);
        var monsterDefinition = new MonsterDefinition
        {
            Id = Guid.NewGuid(),
            Number = 3,
            ObjectKind = NpcObjectKind.Monster,
            MoveRange = moveRange,
            ViewRange = ViewRange,
            AttackRange = 1,
            AttackDelay = TimeSpan.FromMilliseconds(30),
            MoveDelay = TimeSpan.FromMilliseconds(30),
        };
        monsterDefinition.Attributes.Add(new MonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = 100 });
        var spawnArea = new MonsterSpawnArea
        {
            MonsterDefinition = monsterDefinition,
            GameMap = map!.Definition,
            X1 = Start.X,
            Y1 = Start.Y,
            X2 = Start.X,
            Y2 = Start.Y,
            Quantity = 1,
        };

        var monster = new Monster(spawnArea, monsterDefinition, map, NullDropGenerator.Instance, new BasicMonsterIntelligence(), gameContext.PlugInManager, gameContext.PathFinderPool);
        monster.Initialize();
        await map.AddAsync(monster).ConfigureAwait(false);
        monster.OnSpawn();
        return monster;
    }

    private static async ValueTask<Player> CreateObservingPlayerAsync(IGameContext gameContext, Monster monster, Point position)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        player.IsAlive = true;
        player.Position = position;
        await player.CurrentMap!.AddAsync(player).ConfigureAwait(false);
        await monster.AddObserverAsync(player).ConfigureAwait(false);
        return player;
    }
}
