// <copyright file="FollowPartyMemberActionTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlayerActions.Party;
using MUnique.OpenMU.GameLogic.Properties;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Tests the <see cref="FollowPartyMemberAction"/>, which is behind the chat command '/follow charname'.
/// </summary>
[TestFixture]
public class FollowPartyMemberActionTest
{
    private const byte Blocked = 4;
    private const int TerrainHeaderSize = 3;
    private const int MapSide = 256;

    /// <summary>
    /// The x coordinate of a wall which parts the map in two halves.
    /// </summary>
    private const byte WallX = 100;

    private Player _player = null!;
    private GameMapDefinition _dungeon = null!;

    /// <summary>
    /// Creates the following player and a map of two parts without a way between them, with two warps into the first
    /// part and one into the second.
    /// </summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._player = await PlayerTestHelper.CreatePlayerAsync(GameContextTestHelper.CreateGameContext()).ConfigureAwait(false);
        await this._player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        this._player.Attributes![Stats.Level] = 100;
        this._player.Money = 100000;
        this._dungeon = new Persistence.BasicModel.GameMapDefinition { Number = 1, TerrainData = CreateDividedTerrain() };
        this.AddWarp(1, this._dungeon, 20, 20, 30);
        this.AddWarp(2, this._dungeon, 80, 200, 50);
        this.AddWarp(3, this._dungeon, 200, 200, 70);
    }

    /// <summary>
    /// Tests that the warp is used from which the member is reached on foot on the shortest way.
    /// </summary>
    /// <param name="x">The x coordinate of the member.</param>
    /// <param name="y">The y coordinate of the member.</param>
    /// <param name="expectedIndex">The index of the expected warp.</param>
    [TestCase(30, 40, 1)]
    [TestCase(90, 190, 2)]
    [TestCase(110, 190, 3, Description = "The second warp is nearer, but behind the wall.")]
    public void SelectsNearestReachableWarp(byte x, byte y, int expectedIndex)
    {
        var warp = FollowPartyMemberAction.SelectWarp(this._player, this.CreateMember(new Point(x, y)));

        Assert.That(warp?.Index, Is.EqualTo(expectedIndex));
    }

    /// <summary>
    /// Tests that a farther warp is used when the level is too low for the nearest, and the nearest when it's too low for all:
    /// the warp is refused then with the level which is required.
    /// </summary>
    /// <param name="level">The level of the player.</param>
    /// <param name="expectedIndex">The index of the expected warp.</param>
    [TestCase(49, 1)]
    [TestCase(50, 2)]
    [TestCase(10, 2)]
    public void SelectsWarpByLevel(int level, int expectedIndex)
    {
        this._player.Attributes![Stats.Level] = level;

        var warp = FollowPartyMemberAction.SelectWarp(this._player, this.CreateMember(new Point(90, 190)));

        Assert.That(warp?.Index, Is.EqualTo(expectedIndex));
    }

    /// <summary>
    /// Tests that there is no warp to a map which isn't in the warp list, and none by entries which aren't warpable.
    /// </summary>
    [Test]
    public void NoWarpToMapWhichIsNotInWarpList()
    {
        var eventMap = new Persistence.BasicModel.GameMapDefinition { Number = 9, TerrainData = CreateDividedTerrain() };
        Assert.That(FollowPartyMemberAction.SelectWarp(this._player, this.CreateMember(new Point(30, 40), eventMap)), Is.Null);

        foreach (var warp in this._player.GameContext.Configuration.WarpList)
        {
            warp.IsWarpable = false;
        }

        Assert.That(FollowPartyMemberAction.SelectWarp(this._player, this.CreateMember(new Point(30, 40))), Is.Null);
    }

    /// <summary>
    /// Tests that only members of the own party can be followed.
    /// </summary>
    [Test]
    public async Task OnlyPartyMembersCanBeFollowedAsync()
    {
        var action = new FollowPartyMemberAction();
        await action.FollowAsync(this._player, "Stranger").ConfigureAwait(false);
        this.VerifyMessage(nameof(PlayerMessage.YouAreNotInParty));

        await this.CreatePartyAsync().ConfigureAwait(false);
        await action.FollowAsync(this._player, "Stranger").ConfigureAwait(false);
        this.VerifyMessage(nameof(PlayerMessage.PlayerIsNotInYourParty), "Stranger");
        Assert.That(this._player.Money, Is.EqualTo(100000));
    }

    /// <summary>
    /// Tests that the rules of the warp list apply: the costs are paid, and murderers are refused.
    /// </summary>
    /// <param name="state">The state of the character.</param>
    /// <param name="expectedMoney">The money which is expected to be left.</param>
    [TestCase(HeroState.Normal, 99000)]
    [TestCase(HeroState.PlayerKiller2ndStage, 100000)]
    public async Task FollowsByRulesOfWarpListAsync(HeroState state, int expectedMoney)
    {
        this._player.SelectedCharacter!.State = state;
        await this.CreatePartyAsync().ConfigureAwait(false);

        await new FollowPartyMemberAction().FollowAsync(this._player, "MEMBER").ConfigureAwait(false);

        Assert.That(this._player.Money, Is.EqualTo(expectedMoney));
    }

    private static byte[] CreateDividedTerrain()
    {
        var terrain = new byte[TerrainHeaderSize + (MapSide * MapSide)];
        for (var y = 0; y < MapSide; y++)
        {
            terrain[TerrainHeaderSize + (y * MapSide) + WallX] = Blocked;
        }

        return terrain;
    }

    private void AddWarp(int index, GameMapDefinition map, byte x, byte y, int level)
    {
        this._player.GameContext.Configuration.WarpList.Add(new Persistence.BasicModel.WarpInfo
        {
            Index = index,
            Name = $"Dungeon{index}",
            LevelRequirement = level,
            Costs = 1000,
            Gate = new Persistence.BasicModel.ExitGate { Map = map, X1 = x, Y1 = y, X2 = (byte)(x + 2), Y2 = (byte)(y + 2) },
        });
    }

    private async ValueTask CreatePartyAsync()
    {
        var party = new Party(new PartyManager(5, new NullLogger<Party>()), 5, new NullLogger<Party>());
        await party.AddAsync(this._player).ConfigureAwait(false);
        await party.AddAsync(this.CreateMember(new Point(30, 40))).ConfigureAwait(false);
    }

    private IPartyMember CreateMember(Point position, GameMapDefinition? map = null)
    {
        var member = new Mock<IPartyMember>();
        member.SetupAllProperties();
        member.SetupGet(m => m.Name).Returns("Member");
        member.SetupGet(m => m.IsConnected).Returns(true);
        member.SetupGet(m => m.CurrentMap).Returns(new GameMap(map ?? this._dungeon, TimeSpan.FromMinutes(1), 16));
        member.Object.Position = position;
        return member.Object;
    }

    private void VerifyMessage(string key, params object[] arguments)
    {
        var message = this._player.GetLocalizedMessage(key, arguments);
        Mock.Get(this._player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!).Verify(v => v.ShowMessageAsync(message, MessageType.BlueNormal), Times.Once);
    }
}
