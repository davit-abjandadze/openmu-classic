// <copyright file="GameServerMoveCharacterToTownTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests for <see cref="GameServer.MoveCharacterToTownAsync"/>, with which players move their character to Lorencia on the website.
/// </summary>
[TestFixture]
public class GameServerMoveCharacterToTownTests
{
    private const string LoginName = "player";
    private const string CharacterName = "Hunter";

    private GameServer _gameServer = null!;
    private GameMapDefinition _lorencia = null!;
    private GameMapDefinition _dungeon = null!;
    private MiniGameContext? _game;

    /// <summary>Creates the game server with two maps.</summary>
    [SetUp]
    public void SetUp()
    {
        var configuration = TestGameServers.CreateStartableConfiguration();
        configuration.RecoveryInterval = int.MaxValue;
        this._dungeon = AddMap(configuration, 1, 50);
        this._lorencia = AddMap(configuration, 0, 130);
        this._gameServer = TestGameServers.Create(configuration);
    }

    /// <summary>Disposes the event and the game server, which stops its timers.</summary>
    /// <returns>The task.</returns>
    [TearDown]
    public async Task TearDownAsync()
    {
        if (this._game is { } game)
        {
            this._game = null;
            await game.DisposeAsync().ConfigureAwait(false);
        }

        await this._gameServer.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>The character in the game is warped to the gate of Lorencia, and only this one.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task CharacterInGameIsWarpedAsync()
    {
        var player = await this.AddPlayerAsync(LoginName, CharacterName).ConfigureAwait(false);
        var other = await this.AddPlayerAsync("player2", "Mage").ConfigureAwait(false);

        var result = await this._gameServer.MoveCharacterToTownAsync(LoginName, CharacterName).ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(TownMoveResult.Moved));
            this.AssertIsInTown(player);
            Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.ChangingMap));
            Assert.That(other.SelectedCharacter!.CurrentMap, Is.SameAs(this._dungeon));
        });
        Mock.Get(player.ViewPlugIns.GetPlugIn<IMapChangePlugIn>()!).Verify(p => p.MapChangeAsync(), Times.Once);
    }

    /// <summary>A client which never finished loading a map gets the map change again; that's a typical stuck character.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task CharacterStuckInMapChangeIsWarpedAsync()
    {
        var player = await this.AddPlayerAsync(LoginName, CharacterName).ConfigureAwait(false);
        await player.WarpToAsync(this._dungeon.ExitGates.First()).ConfigureAwait(false);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.ChangingMap), "precondition");

        var result = await this._gameServer.MoveCharacterToTownAsync(LoginName, CharacterName).ConfigureAwait(false);
        await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(TownMoveResult.Moved));
            this.AssertIsInTown(player);
            Assert.That(player.CurrentMap?.Definition, Is.SameAs(this._lorencia));
            Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.EnteredWorld));
        });
    }

    /// <summary>During a trade, with an open dialog, dead, in an event or in a duel, the character stays where it is.</summary>
    /// <param name="situation">The situation.</param>
    /// <returns>The task.</returns>
    [TestCase("trade")]
    [TestCase("dialog")]
    [TestCase("dead")]
    [TestCase("event")]
    [TestCase("duel")]
    [TestCase("teleport")]
    public async Task BusyCharacterStaysAsync(string situation)
    {
        var player = await this.AddPlayerAsync(LoginName, CharacterName).ConfigureAwait(false);
        switch (situation)
        {
            case "trade":
                await player.PlayerState.TryAdvanceToAsync(PlayerState.TradeRequested).ConfigureAwait(false);
                await player.PlayerState.TryAdvanceToAsync(PlayerState.TradeOpened).ConfigureAwait(false);
                break;
            case "dialog":
                await player.PlayerState.TryAdvanceToAsync(PlayerState.NpcDialogOpened).ConfigureAwait(false);
                break;
            case "dead":
                player.IsAlive = false;
                break;
            case "event":
                var definition = new BasicModel.MiniGameDefinition { Type = MiniGameType.DevilSquare, Entrance = this._dungeon.ExitGates.First() };
                var mapInitializer = new MapInitializer(player.GameContext.Configuration, NullLogger<MapInitializer>.Instance, NullDropGenerator.Instance, null)
                {
                    PlugInManager = player.GameContext.PlugInManager,
                    PathFinderPool = player.GameContext.PathFinderPool,
                };
                this._game = new DevilSquareContext(new MiniGameMapKey(0, 1, string.Empty), definition, player.GameContext, mapInitializer);
                player.CurrentMiniGame = this._game;
                break;
            case "duel":
                player.DuelRoom = new DuelRoom(new BasicModel.DuelArea(), player, await this.AddPlayerAsync("player2", "Mage").ConfigureAwait(false));
                break;
            default:
                player.IsTeleporting = true;
                break;
        }

        var result = await this._gameServer.MoveCharacterToTownAsync(LoginName, CharacterName).ConfigureAwait(false);

        Assert.That(result, Is.EqualTo(TownMoveResult.Busy));
        Assert.That(player.SelectedCharacter!.CurrentMap, Is.SameAs(this._dungeon));
        Mock.Get(player.ViewPlugIns.GetPlugIn<IMapChangePlugIn>()!).Verify(p => p.MapChangeAsync(), Times.Never);
    }

    /// <summary>Another character than the one in the game isn't moved, because the game has the old place loaded.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OtherCharacterOfAccountAsync()
    {
        var player = await this.AddPlayerAsync(LoginName, "Mage").ConfigureAwait(false);

        Assert.That(await this._gameServer.MoveCharacterToTownAsync(LoginName, CharacterName).ConfigureAwait(false), Is.EqualTo(TownMoveResult.OtherCharacter));
        Assert.That(player.SelectedCharacter!.CurrentMap, Is.SameAs(this._dungeon));
    }

    /// <summary>An offline session ends, so that the saved character can be moved.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OfflineSessionEndsAsync()
    {
        var offlinePlayer = new OfflinePlayer(this._gameServer.Context);
        await this._gameServer.Context.AddPlayerAsync(offlinePlayer).ConfigureAwait(false);
        Assert.That(this._gameServer.Context.OfflinePlayerManager.TryAdd(LoginName, offlinePlayer), Is.True);

        Assert.That(await this._gameServer.MoveCharacterToTownAsync(LoginName, CharacterName).ConfigureAwait(false), Is.EqualTo(TownMoveResult.NotInGame));
        Assert.That(this._gameServer.Context.OfflinePlayerManager.IsActive(LoginName), Is.False);
    }

    /// <summary>An account which isn't on the game server.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task UnknownAccountAsync()
        => Assert.That(await this._gameServer.MoveCharacterToTownAsync(LoginName, CharacterName).ConfigureAwait(false), Is.EqualTo(TownMoveResult.NotInGame));

    /// <summary>A saved character gets the place of the gate, unless Lorencia is deactivated.</summary>
    /// <param name="isTownActive">If set to <c>true</c>, Lorencia is active.</param>
    [TestCase(true)]
    [TestCase(false)]
    public void SavedCharacter(bool isTownActive)
    {
        this._lorencia.IsActive = isTownActive;
        var character = new BasicModel.Character { CurrentMap = this._dungeon, PositionX = 1, PositionY = 2 };

        Assert.That(new MoveToTownAction().TryMoveSavedCharacter(character, this._gameServer.Context.Configuration), Is.EqualTo(isTownActive));
        Assert.That(character.CurrentMap, Is.SameAs(isTownActive ? this._lorencia : this._dungeon));
        Assert.That(character.PositionX, isTownActive ? Is.InRange(130, 132) : Is.EqualTo(1));
        Assert.That(character.PositionY, isTownActive ? Is.InRange(130, 132) : Is.EqualTo(2));
    }

    private static GameMapDefinition AddMap(BasicModel.GameConfiguration configuration, short number, byte gatePosition)
    {
        var map = new BasicModel.GameMapDefinition { Number = number, Name = $"Map {number}", IsActive = true, TerrainData = new byte[ushort.MaxValue + 3] };
        map.ExitGates.Add(new BasicModel.ExitGate { Map = map, IsSpawnGate = true, X1 = gatePosition, Y1 = gatePosition, X2 = (byte)(gatePosition + 2), Y2 = (byte)(gatePosition + 2) });
        configuration.Maps.Add(map);
        return map;
    }

    private void AssertIsInTown(Player player)
    {
        Assert.That(player.SelectedCharacter!.CurrentMap, Is.SameAs(this._lorencia));
        Assert.That(player.SelectedCharacter.PositionX, Is.InRange(130, 132));
        Assert.That(player.SelectedCharacter.PositionY, Is.InRange(130, 132));
    }

    private async ValueTask<Player> AddPlayerAsync(string loginName, string characterName)
    {
        var character = PlayerTestHelper.CreateCharacter(this._gameServer.Context);
        character.Name = characterName;
        character.CurrentMap = this._dungeon;
        character.PositionX = 60;
        character.PositionY = 60;
        var player = await PlayerTestHelper.CreatePlayerAsync(this._gameServer.Context, character).ConfigureAwait(false);
        player.Account = new BasicModel.Account { LoginName = loginName };
        await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        player.IsAlive = true;
        await this._gameServer.Context.AddPlayerAsync(player).ConfigureAwait(false);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.EnteredWorld), "precondition");
        return player;
    }
}
