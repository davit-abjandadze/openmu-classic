// <copyright file="FarmReturnPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.FarmReturn;

using System.IO;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.FarmReturn;
using MUnique.OpenMU.GameLogic.MuHelper;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlugIns.CharacterNotifications;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.GameServer.RemoteView.MuHelper;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests for the <see cref="FarmReturnPlugIn"/>.
/// </summary>
[TestFixture]
public class FarmReturnPlugInTest
{
    private const string LoginName = "hunter01";
    private const string CharacterName = "Hunter";
    private const int Money = 1_000_000;
    private const int WarpCosts = 2000;

    /// <summary>
    /// There is no way on foot over this column of the map.
    /// </summary>
    private const byte WallX = 50;

    private static readonly Point Town = new(10, 10);
    private static readonly Point WarpTarget = new(97, 50);
    private static readonly Point HuntingGround = new(100, 50);

    private readonly List<GameEvent> _events = [];
    private readonly ManualTimeProvider _time = new();
    private string _directory = null!;
    private LoginServer.LoginServer _loginServer = null!;
    private GameServerContext _game = null!;
    private FarmReturnPlugIn _plugIn = null!;

    /// <summary>
    /// Creates a game server with one map, and the plugin with an own directory. The way from the town to the hunting ground
    /// begins with the warp list.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._events.Clear();
        this._directory = Path.Combine(Path.GetTempPath(), "openmu-farm-return-" + Guid.NewGuid().ToString("N"));
        this._loginServer = new LoginServer.LoginServer();
        this._game = LoginTestSetup.CreateGameServerContext(new InMemoryPersistenceContextProvider(), this._loginServer);
        var map = this._game.Configuration.Maps.Single();
        map.Name = "Dungeon";
        map.IsActive = true;
        for (var y = 0; y <= byte.MaxValue; y++)
        {
            map.TerrainData![3 + (y * 256) + WallX] = 4;
        }

        var gate = new Persistence.BasicModel.ExitGate { Map = map, X1 = WarpTarget.X, X2 = WarpTarget.X, Y1 = WarpTarget.Y, Y2 = WarpTarget.Y };
        this._game.Configuration.WarpList.Add(new Persistence.BasicModel.WarpInfo { Name = "Dungeon", Gate = gate, Costs = WarpCosts, LevelRequirement = 50, IsWarpable = true });
        Mock.Get(this._game.EventPublisher)
            .Setup(p => p.GameEventAsync(It.IsAny<GameEvent>()))
            .Callback<GameEvent>(this._events.Add)
            .Returns(ValueTask.CompletedTask);
        this._plugIn = this.CreatePlugIn();
        this._game.PlugInManager.RegisterPlugInAtPlugInPoint<IChatCommandPlugIn>(this._plugIn);
        this._game.PlugInManager.RegisterPlugInAtPlugInPoint<IChatCommandPlugIn>(new SaveFarmPlaceChatCommandPlugIn());
    }

    /// <summary>
    /// Stops the timers and deletes the files.
    /// </summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        await this._game.DisposeAsync().ConfigureAwait(false);
        if (Directory.Exists(this._directory))
        {
            Directory.Delete(this._directory, true);
        }
    }

    /// <summary>
    /// Tests that a character whose player is in the game is warped to the map, pays for it, walks to its last place and hunts there.
    /// </summary>
    [Test]
    public async Task OnlineCharacterHuntsAtLastPlaceAgainAsync()
    {
        var player = await this.CreateDeadHunterAsync().ConfigureAwait(false);
        var money = player.Money;

        Assert.That(await this.RequestAsync().ConfigureAwait(false), Is.EqualTo(new FarmReturnAnswer(FarmReturnResult.Accepted, 0)));
        await this.RunAsync(1).ConfigureAwait(false);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.ChangingMap), "the client has to load the map");
        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).State, Is.EqualTo(FarmCharacterState.Returning));

        await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        await this.RunAsync(1).ConfigureAwait(false);
        Assert.That(player.MuHelper.StartedAtUtc, Is.Null, "the client may not know everything about its character yet");
        Assert.That(GetWalks(player), Is.Empty);
        await this.RunAsync(2).ConfigureAwait(false);
        Assert.That(player.Position, Is.EqualTo(WarpTarget));
        Assert.That(GetWalks(player), Is.EqualTo(new[] { HuntingGround }));

        player.Position = new Point(99, 50);
        await this.RunAsync(2).ConfigureAwait(false);
        Assert.That(player.MuHelper.StartedAtUtc, Is.Null, "it's not there yet");
        Assert.That(this.GetReturns(), Is.Empty);

        player.Position = HuntingGround;
        await this.RunAsync(1).ConfigureAwait(false);
        Assert.That(player.Attributes![Stats.IsMuHelperActive], Is.EqualTo(1));
        Assert.That(player.Money, Is.LessThanOrEqualTo(money - WarpCosts));
        Assert.That(this.GetReturns(), Is.EqualTo(new[] { new CharacterReturnedToFarmEvent(0, this._time.UtcNow, CharacterName, "Dungeon", FarmReturnResult.Returned, 0, false) }));
        var info = await this.GetInfoAsync().ConfigureAwait(false);
        Assert.That((info.State, info.IsUnlocked, info.FreeReturnsLeft), Is.EqualTo((FarmCharacterState.Hunting, false, 2)));
    }

    /// <summary>
    /// Tests that a character which can reach the place on foot isn't warped, so that neither zen nor a level is needed.
    /// </summary>
    [Test]
    public async Task ReachablePlaceIsReachedOnFootAsync()
    {
        var player = await this.CreateDeadHunterAsync().ConfigureAwait(false);
        player.Position = new Point(180, 90);
        var warp = this._game.Configuration.WarpList.Single();
        (warp.Costs, warp.LevelRequirement) = (Money * 2, 300);

        Assert.That((await this.RequestAsync().ConfigureAwait(false)).Result, Is.EqualTo(FarmReturnResult.Accepted));
        await this.RunAsync(5).ConfigureAwait(false);

        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.EnteredWorld));
        Assert.That(player.Position, Is.EqualTo(new Point(180, 90)), "the client walks");
        Assert.That(GetWalks(player), Is.EqualTo(new[] { HuntingGround }));
        Assert.That(player.Money, Is.EqualTo(Money));
        Assert.That((await this.RequestAsync().ConfigureAwait(false)).Result, Is.EqualTo(FarmReturnResult.OnTheWay));

        player.Position = HuntingGround;
        await this.RunAsync(1).ConfigureAwait(false);
        Assert.That(this.GetReturns().Single().Result, Is.EqualTo(FarmReturnResult.Returned));
    }

    /// <summary>
    /// Tests that somebody else on the place doesn't matter: the character hunts next to it.
    /// </summary>
    [Test]
    public async Task CharacterHuntsNextToTakenPlaceAsync()
    {
        var player = await this.CreateDeadHunterAsync().ConfigureAwait(false);
        await this.RequestAsync().ConfigureAwait(false);
        await this.ArriveAsync(player, new Point(99, 51)).ConfigureAwait(false);
        Assert.That(this.GetReturns(), Is.Empty, "it may still walk on");

        await this.RunAsync(3).ConfigureAwait(false);

        Assert.That(this.GetReturns().Single().Result, Is.EqualTo(FarmReturnResult.Returned));
        Assert.That(player.Position, Is.EqualTo(new Point(99, 51)));
    }

    /// <summary>
    /// Tests that a game client which doesn't know how to walk by itself gets its character put to the place.
    /// </summary>
    [Test]
    public async Task OldClientIsPutToPlaceAsync()
    {
        var player = await this.CreateDeadHunterAsync().ConfigureAwait(false);
        await this.RequestAsync().ConfigureAwait(false);
        await this.ArriveAsync(player, WarpTarget).ConfigureAwait(false);
        await this.RunAsync(13).ConfigureAwait(false);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.EnteredWorld), "it may still begin");

        await this.RunAsync(3).ConfigureAwait(false);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.ChangingMap));
        await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        await this.RunAsync(3).ConfigureAwait(false);

        Assert.That(player.Position, Is.EqualTo(HuntingGround));
        Assert.That(this.GetReturns().Single().Result, Is.EqualTo(FarmReturnResult.Returned));
        Assert.That(GetWalks(player), Has.Count.EqualTo(1));
    }

    /// <summary>
    /// Tests that the player gets told when the character stops on the way, because it was moved by hand, and that it doesn't
    /// hunt then.
    /// </summary>
    /// <param name="startsHelper">If set to <c>true</c>, the player turned the MU Helper on; otherwise, the character just stands there.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async Task StoppedCharacterIsReportedAsync(bool startsHelper)
    {
        var player = await this.CreateDeadHunterAsync().ConfigureAwait(false);
        await this.RequestAsync().ConfigureAwait(false);
        await this.ArriveAsync(player, new Point(80, 80)).ConfigureAwait(false);
        if (startsHelper)
        {
            await player.MuHelper.TryStartAsync().ConfigureAwait(false);
            await this.RunAsync(1).ConfigureAwait(false);
        }
        else
        {
            await this.RunAsync(13).ConfigureAwait(false);
            Assert.That(this.GetReturns(), Is.Empty);
            await this.RunAsync(2).ConfigureAwait(false);
        }

        Assert.That(this.GetReturns().Single().Result, Is.EqualTo(FarmReturnResult.StoppedOnTheWay));
        Assert.That(player.Position, Is.EqualTo(new Point(80, 80)));
        Assert.That(player.MuHelper.StartedAtUtc is not null, Is.EqualTo(startsHelper));
        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).FreeReturnsLeft, Is.EqualTo(3));
    }

    /// <summary>
    /// Tests that a character which dies on the way still gets to the same place, and that its death is always reported.
    /// </summary>
    [Test]
    public async Task DeathOnTheWayKeepsPlaceAsync()
    {
        var player = await this.CreateAutomaticHunterAsync().ConfigureAwait(false);
        player.Position = new Point(110, 50);
        await this._plugIn.SavePlaceAsync(player, "Other").ConfigureAwait(false);
        player.Position = HuntingGround;
        await this.DieAsync(player).ConfigureAwait(false);
        Assert.That((await this.RequestAsync(1).ConfigureAwait(false)).Result, Is.EqualTo(FarmReturnResult.Accepted));
        await this.ArriveAsync(player, new Point(104, 50)).ConfigureAwait(false);
        await this.RunAsync(8).ConfigureAwait(false);

        Assert.That(await this.DieAsync(player).ConfigureAwait(false), Is.EqualTo(new FarmDeathOutcome(10, true)));
        Assert.That(this.GetReturns(), Is.Empty, "the message about the death is enough");
        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).Places[0] is { X: 100, Y: 50 }, Is.True, "the last place is where it hunted");
        await this.RunAsync(9).ConfigureAwait(false);
        await this.ArriveAsync(player, new Point(110, 50)).ConfigureAwait(false);

        Assert.That(this.GetReturns().Single() is { Result: FarmReturnResult.Returned, PlaceName: "Other" }, Is.True);
    }

    /// <summary>
    /// Tests that a character which died without its game client starts a new session, which has only the time which was left.
    /// </summary>
    [Test]
    public async Task OfflineCharacterHuntsOnWithRemainingTimeAsync()
    {
        await this.CreateDeadHunterAsync().ConfigureAwait(false);
        await this.LeaveAsync(TimeSpan.FromHours(3)).ConfigureAwait(false);
        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).State, Is.EqualTo(FarmCharacterState.NotInGame));

        Assert.That((await this.RequestAsync().ConfigureAwait(false)).Result, Is.EqualTo(FarmReturnResult.Accepted));
        await this.RunAsync(1).ConfigureAwait(false);
        Assert.That(this._game.OfflinePlayerManager.TryGetPlayer(LoginName, out var session), Is.True);
        Assert.That(this.GetReturns(), Is.Empty, "it has to walk");
        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).State, Is.EqualTo(FarmCharacterState.Returning));
        await this.WaitForReturnsAsync(1).ConfigureAwait(false);

        Assert.That(this.GetReturns().Single().Result, Is.EqualTo(FarmReturnResult.Returned));
        Assert.That(session!.Position, Is.EqualTo(HuntingGround));
        Assert.That(session.HuntingOrigin, Is.EqualTo(HuntingGround));
        Assert.That(DateTime.UtcNow - session.StartTimestamp, Is.EqualTo(TimeSpan.FromHours(3)).Within(TimeSpan.FromMinutes(1)));
        Assert.That(session.Money, Is.LessThanOrEqualTo(Money - WarpCosts));
        Assert.That(await this._loginServer.TryLoginAsync(LoginName, 1).ConfigureAwait(false), Is.False, "the session holds the account");
        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).State, Is.EqualTo(FarmCharacterState.HuntingOffline));

        // It hunts already, so it's only moved when the player wants it anyway. It keeps its session, and walks without a warp.
        var money = session.Money;
        session.Position = new Point(102, 52);
        Assert.That((await this.RequestAsync().ConfigureAwait(false)).Result, Is.EqualTo(FarmReturnResult.AlreadyHunting));
        Assert.That((await this.RequestAsync(evenIfHunting: true).ConfigureAwait(false)).Result, Is.EqualTo(FarmReturnResult.Accepted));
        await this.WaitForReturnsAsync(2).ConfigureAwait(false);
        Assert.That(this.GetReturns().Select(e => e.Result), Is.EqualTo(new[] { FarmReturnResult.Returned, FarmReturnResult.Returned }));
        Assert.That(session.Money, Is.GreaterThan(money - WarpCosts));
        Assert.That(session.Position, Is.EqualTo(HuntingGround));
        Assert.That(this._game.OfflinePlayerManager.TryGetPlayer(LoginName, out var sameSession) && sameSession == session, Is.True);
    }

    /// <summary>
    /// Tests that there is no new time for hunting without the game client.
    /// </summary>
    [Test]
    public async Task UsedUpTimeIsNotGivenAgainAsync()
    {
        await this.CreateDeadHunterAsync().ConfigureAwait(false);
        await this.LeaveAsync(new MuHelperConfiguration().MaximumOfflineSessionDuration).ConfigureAwait(false);

        Assert.That((await this.RequestAsync().ConfigureAwait(false)).Result, Is.EqualTo(FarmReturnResult.SessionTimeOver));
        Assert.That(this._game.OfflinePlayerManager.IsActive(LoginName), Is.False);
    }

    /// <summary>
    /// Tests that a character isn't sent back while its account is used otherwise, banned, or its MU Helper was never set up.
    /// </summary>
    /// <param name="isOwnerLoggedIn">If set to <c>true</c>, the owner is on the character selection.</param>
    /// <param name="state">The state of the account.</param>
    /// <param name="hasSettings">If set to <c>true</c>, the MU Helper was set up.</param>
    /// <param name="expected">The expected result.</param>
    [TestCase(true, AccountState.Normal, true, FarmReturnResult.AccountInUse)]
    [TestCase(false, AccountState.Banned, true, FarmReturnResult.AccountInUse)]
    [TestCase(false, AccountState.TemporarilyBanned, true, FarmReturnResult.AccountInUse)]
    [TestCase(false, AccountState.Normal, false, FarmReturnResult.NoHelperSettings)]
    public async Task UnavailableAccountStaysOutOfGameAsync(bool isOwnerLoggedIn, AccountState state, bool hasSettings, FarmReturnResult expected)
    {
        await this.CreateDeadHunterAsync(state, hasSettings).ConfigureAwait(false);
        await this.LeaveAsync(TimeSpan.FromHours(1)).ConfigureAwait(false);
        if (isOwnerLoggedIn)
        {
            Assert.That(await this._loginServer.TryLoginAsync(LoginName, 0).ConfigureAwait(false), Is.True);
        }

        var answer = await this.RequestAsync().ConfigureAwait(false);
        await this.RunAsync(1).ConfigureAwait(false);

        Assert.That(answer.Result == FarmReturnResult.Accepted ? this.GetReturns().Single().Result : answer.Result, Is.EqualTo(expected));
        Assert.That(this._game.OfflinePlayerManager.IsActive(LoginName), Is.False);
        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).FreeReturnsLeft, Is.EqualTo(3), "only a successful return counts");
    }

    /// <summary>
    /// Tests that a character which can't go to the place without its game client leaves the game again, without paying anything.
    /// </summary>
    [Test]
    public async Task RefusedOfflineCharacterLeavesGameAsync()
    {
        await this.CreateDeadHunterAsync().ConfigureAwait(false);
        await this.LeaveAsync(TimeSpan.FromHours(1)).ConfigureAwait(false);
        this._game.Configuration.WarpList.Single().LevelRequirement = 300;

        await this.RequestAsync().ConfigureAwait(false);
        await this.RunAsync(1).ConfigureAwait(false);

        Assert.That(this.GetReturns().Single() is { Result: FarmReturnResult.LevelTooLow, Value: 300 }, Is.True);
        Assert.That(this._game.OfflinePlayerManager.IsActive(LoginName), Is.False);
        Assert.That(await this._loginServer.TryLoginAsync(LoginName, 1).ConfigureAwait(false), Is.True, "the account is free again");
        Assert.That((await this.LoadAccountAsync().ConfigureAwait(false)).Characters.Single().Inventory!.Money, Is.EqualTo(Money));
    }

    /// <summary>
    /// Tests that a place can only be reached like with the warp list.
    /// </summary>
    /// <param name="reason">What prevents it.</param>
    /// <param name="expected">The expected result.</param>
    /// <param name="value">The expected value.</param>
    [TestCase("level", FarmReturnResult.LevelTooLow, 101)]
    [TestCase("murderer", FarmReturnResult.Murderer, 0)]
    [TestCase("boss", FarmReturnResult.NearBoss, 0)]
    [TestCase("noWarp", FarmReturnResult.PlaceNotAvailable, 0)]
    [TestCase("safezone", FarmReturnResult.PlaceNotAvailable, 0)]
    [TestCase("inactiveMap", FarmReturnResult.PlaceNotAvailable, 0)]
    [TestCase("window", FarmReturnResult.Busy, 0)]
    [TestCase("freeReturns", FarmReturnResult.NotUnlocked, 0)]
    public async Task ImpossibleReturnIsRefusedAsync(string reason, FarmReturnResult expected, int value)
    {
        var player = await this.CreateDeadHunterAsync().ConfigureAwait(false);
        var map = this._game.Configuration.Maps.Single();
        switch (reason)
        {
            case "level":
                this._game.Configuration.WarpList.Single().LevelRequirement = 101;
                break;
            case "murderer":
                player.SelectedCharacter!.State = HeroState.PlayerKiller1stStage;
                break;
            case "boss":
                map.MonsterSpawns.Add(new Persistence.BasicModel.MonsterSpawnArea
                {
                    MonsterDefinition = new Persistence.BasicModel.MonsterDefinition { RespawnDelay = TimeSpan.FromHours(12) },
                    SpawnTrigger = SpawnTrigger.Automatic,
                    X1 = 110,
                    X2 = 110,
                    Y1 = 50,
                    Y2 = 50,
                });
                break;
            case "noWarp":
                this._game.Configuration.WarpList.Clear();
                break;
            case "safezone":
                player.CurrentMap!.Terrain.SafezoneMap[HuntingGround.X, HuntingGround.Y] = true;
                break;
            case "inactiveMap":
                map.IsActive = false;
                break;
            case "window":
                await player.PlayerState.TryAdvanceToAsync(PlayerState.NpcDialogOpened).ConfigureAwait(false);
                break;
            default:
                this._plugIn.Configuration!.FreeReturns = 0;
                break;
        }

        Assert.That(await this.RequestAsync().ConfigureAwait(false), Is.EqualTo(new FarmReturnAnswer(expected, value)));
        await this.RunAsync(3).ConfigureAwait(false);
        Assert.That(player.Position, Is.EqualTo(Town));
        Assert.That(player.Money, Is.EqualTo(Money));
        Assert.That(this.GetReturns(), Is.Empty);
    }

    /// <summary>
    /// Tests that the answer names the needed zen.
    /// </summary>
    [Test]
    public async Task MissingZenIsNamedAsync()
    {
        var player = await this.CreateDeadHunterAsync().ConfigureAwait(false);
        player.Money = WarpCosts - 1;

        var answer = await this.RequestAsync().ConfigureAwait(false);

        Assert.That(answer.Result, Is.EqualTo(FarmReturnResult.NotEnoughZen));
        Assert.That(answer.Value, Is.GreaterThanOrEqualTo(WarpCosts));
    }

    /// <summary>
    /// Tests that the returns can be tried out, and that they're only possible with the status after that.
    /// </summary>
    [Test]
    public async Task FreeReturnsAreUsedUpAsync()
    {
        var player = await this.CreateDeadHunterAsync().ConfigureAwait(false);
        for (var i = 0; i < 3; i++)
        {
            await this.DieAsync(player).ConfigureAwait(false);
            Assert.That((await this.RequestAsync(evenIfHunting: true).ConfigureAwait(false)).Result, Is.EqualTo(FarmReturnResult.Accepted));
            await this.ArriveAsync(player).ConfigureAwait(false);
        }

        Assert.That((await this.RequestAsync(evenIfHunting: true).ConfigureAwait(false)).Result, Is.EqualTo(FarmReturnResult.NotUnlocked));

        await this.DieAsync(player).ConfigureAwait(false);
        await this.UnlockAsync(player).ConfigureAwait(false);
        Assert.That((await this.RequestAsync(evenIfHunting: true).ConfigureAwait(false)).Result, Is.EqualTo(FarmReturnResult.Accepted));
        await this.ArriveAsync(player).ConfigureAwait(false);
        Assert.That(this.GetReturns().Select(e => e.Result), Has.Exactly(4).EqualTo(FarmReturnResult.Returned));
        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).IsUnlocked, Is.True);
    }

    /// <summary>
    /// Tests that a character goes back by itself after a death, but only a few times within an hour.
    /// </summary>
    [Test]
    public async Task CharacterReturnsByItselfAsync()
    {
        var player = await this.CreateHunterAsync().ConfigureAwait(false);
        Assert.That(await this._plugIn.TrySetAutomaticAsync(this._game, LoginName, CharacterName, true).ConfigureAwait(false), Is.False, "it's not a part of the free returns");
        await this.UnlockAsync(player).ConfigureAwait(false);
        Assert.That(await this._plugIn.TrySetAutomaticAsync(this._game, LoginName, CharacterName, true).ConfigureAwait(false), Is.True);

        for (var i = 0; i < 3; i++)
        {
            Assert.That((await this.DieAsync(player).ConfigureAwait(false)).ReturnsInSeconds, Is.EqualTo(10));
            await this.RunAsync(9).ConfigureAwait(false);
            Assert.That(player.Position, Is.EqualTo(Town));
            await this.ArriveAsync(player).ConfigureAwait(false);
            Assert.That(player.Position, Is.EqualTo(HuntingGround));
        }

        Assert.That(this.GetReturns().Select(e => (e.Result, e.IsAutomatic)), Is.EqualTo(Enumerable.Repeat((FarmReturnResult.Returned, true), 3)));
        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).AutomaticReturnsLeft, Is.Zero);
        Assert.That((await this.DieAsync(player).ConfigureAwait(false)).ReturnsInSeconds, Is.Null);
        await this.RunAsync(30).ConfigureAwait(false);
        Assert.That(player.Position, Is.EqualTo(Town));

        this._time.Advance(TimeSpan.FromHours(1));
        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).AutomaticReturnsLeft, Is.EqualTo(3));
    }

    /// <summary>
    /// Tests that two accounts of the same player have nothing to do with each other: only the character for which the automatic
    /// return was turned on goes back, also when both accounts bought it, and each account has its own free returns.
    /// </summary>
    [Test]
    public async Task OtherAccountIsNotAffectedAsync()
    {
        const string otherLogin = "hunter02";
        const string otherCharacter = "Second";
        var player = await this.CreateHunterAsync().ConfigureAwait(false);
        var other = await this.CreateHunterAsync(loginName: otherLogin, characterName: otherCharacter).ConfigureAwait(false);
        await this.UnlockAsync(player).ConfigureAwait(false);
        Assert.That(await this._plugIn.TrySetAutomaticAsync(this._game, LoginName, CharacterName, true).ConfigureAwait(false), Is.True);

        Assert.That(await this._plugIn.TrySetAutomaticAsync(this._game, otherLogin, otherCharacter, true).ConfigureAwait(false), Is.False, "it's only bought for the first account");
        Assert.That(await this._plugIn.TrySetAutomaticAsync(this._game, LoginName, otherCharacter, true).ConfigureAwait(false), Is.False, "it's a character of the other account");
        var otherInfo = (await this._plugIn.GetInfosAsync(this._game, otherLogin).ConfigureAwait(false)).Single();
        Assert.That((otherInfo.CharacterName, otherInfo.IsUnlocked, otherInfo.IsAutomatic, otherInfo.FreeReturnsLeft), Is.EqualTo((otherCharacter, false, false, 3)));

        await this.UnlockAsync(other).ConfigureAwait(false);
        Assert.That((await this.DieAsync(other).ConfigureAwait(false)).ReturnsInSeconds, Is.Null, "it's bought, but not turned on");
        Assert.That((await this.DieAsync(player).ConfigureAwait(false)).ReturnsInSeconds, Is.EqualTo(10));
        await this.RunAsync(9).ConfigureAwait(false);
        await this.ArriveAsync(player).ConfigureAwait(false);
        await this.RunAsync(30).ConfigureAwait(false);

        Assert.That(this.GetReturns().Select(e => (e.CharacterName, e.Result, e.IsAutomatic)), Is.EqualTo(new[] { (CharacterName, FarmReturnResult.Returned, true) }));
        Assert.That((player.Position, other.Position), Is.EqualTo((HuntingGround, Town)));
    }

    /// <summary>
    /// Tests that the character stays when its player is there and moved it or turned the MU Helper on again.
    /// </summary>
    /// <param name="startsHelper">If set to <c>true</c>, the player turned the MU Helper on; otherwise, it moved the character.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async Task PlayerWhoIsThereKeepsControlAsync(bool startsHelper)
    {
        var player = await this.CreateAutomaticHunterAsync().ConfigureAwait(false);
        await this.DieAsync(player).ConfigureAwait(false);
        await this.RunAsync(3).ConfigureAwait(false);
        if (startsHelper)
        {
            await player.MuHelper.TryStartAsync().ConfigureAwait(false);
        }
        else
        {
            player.Position = new Point(12, 10);
        }

        var position = player.Position;
        await this.RunAsync(10).ConfigureAwait(false);

        Assert.That(player.Position, Is.EqualTo(position));
        Assert.That(this.GetReturns(), Is.Empty);
    }

    /// <summary>
    /// Tests that a character doesn't go on without its game client when its player closed the game after the death, but that
    /// one which hunted without it already does.
    /// </summary>
    /// <param name="isOffline">If set to <c>true</c>, it hunted without its game client.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async Task ClosedGameIsNotContinuedAsync(bool isOffline)
    {
        var player = await this.CreateAutomaticHunterAsync().ConfigureAwait(false);
        if (isOffline)
        {
            await this.LeaveAsync(TimeSpan.FromHours(1)).ConfigureAwait(false);
            Assert.That((await this.RequestAsync().ConfigureAwait(false)).Result, Is.EqualTo(FarmReturnResult.Accepted));
            await this.WaitForReturnsAsync(1).ConfigureAwait(false);
            Assert.That(this._game.OfflinePlayerManager.TryGetPlayer(LoginName, out var offlinePlayer), Is.True);
            Assert.That(this._plugIn.OnDeath(offlinePlayer!, false).ReturnsInSeconds, Is.EqualTo(10));
            await this._game.OfflinePlayerManager.StopAsync(LoginName).ConfigureAwait(false);
        }
        else
        {
            Assert.That((await this.DieAsync(player).ConfigureAwait(false)).ReturnsInSeconds, Is.EqualTo(10));
            await this.LeaveAsync(TimeSpan.Zero).ConfigureAwait(false);
        }

        this._events.Clear();
        await this.RunAsync(10).ConfigureAwait(false);
        if (isOffline)
        {
            await this.WaitForReturnsAsync(1).ConfigureAwait(false);
        }

        Assert.That(this._game.OfflinePlayerManager.TryGetPlayer(LoginName, out _), Is.EqualTo(isOffline));
        Assert.That(this.GetReturns().Select(e => e.Result), Is.EqualTo(isOffline ? [FarmReturnResult.Returned] : Array.Empty<FarmReturnResult>()));
    }

    /// <summary>
    /// Tests that a character which was killed by another player waits longer, with and without a button.
    /// </summary>
    /// <param name="isAutomatic">If set to <c>true</c>, it goes back by itself.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async Task KilledByPlayerWaitsLongerAsync(bool isAutomatic)
    {
        var player = isAutomatic ? await this.CreateAutomaticHunterAsync().ConfigureAwait(false) : await this.CreateHunterAsync().ConfigureAwait(false);
        Assert.That((await this.DieAsync(player, true).ConfigureAwait(false)).ReturnsInSeconds, Is.EqualTo(isAutomatic ? 60 : null));
        await this.RunAsync(5).ConfigureAwait(false);
        if (!isAutomatic)
        {
            Assert.That(await this.RequestAsync().ConfigureAwait(false), Is.EqualTo(new FarmReturnAnswer(FarmReturnResult.Accepted, 55)));
        }

        await this.RunAsync(54).ConfigureAwait(false);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.EnteredWorld));
        await this.RunAsync(1).ConfigureAwait(false);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.ChangingMap));
    }

    /// <summary>
    /// Tests that a pressed button is remembered while the character is dead, and that an unanswered request of another player doesn't matter.
    /// </summary>
    [Test]
    public async Task ButtonIsRememberedUntilRespawnAsync()
    {
        var player = await this.CreateHunterAsync().ConfigureAwait(false);
        await player.MuHelper.StopAsync().ConfigureAwait(false);
        player.Attributes![Stats.CurrentHealth] = 0;
        player.IsAlive = false;
        this._plugIn.OnDeath(player, false);

        Assert.That((await this.RequestAsync().ConfigureAwait(false)).Result, Is.EqualTo(FarmReturnResult.Accepted));
        await this.RunAsync(3).ConfigureAwait(false);
        Assert.That(this.GetReturns(), Is.Empty);

        player.IsAlive = true;
        player.Position = Town;
        player.LastPartyRequester = Mock.Of<IPartyMember>();
        await player.PlayerState.TryAdvanceToAsync(PlayerState.PartyRequest).ConfigureAwait(false);
        await this.ArriveAsync(player).ConfigureAwait(false);
        Assert.That(this.GetReturns().Single().Result, Is.EqualTo(FarmReturnResult.Returned));
    }

    /// <summary>
    /// Tests that the player gets told when the game client doesn't load the map.
    /// </summary>
    [Test]
    public async Task SilentClientIsReportedAsync()
    {
        await this.CreateDeadHunterAsync().ConfigureAwait(false);
        await this.RequestAsync().ConfigureAwait(false);

        await this.RunAsync(65).ConfigureAwait(false);

        Assert.That(this.GetReturns().Single().Result, Is.EqualTo(FarmReturnResult.Failed));
        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).FreeReturnsLeft, Is.EqualTo(3));
    }

    /// <summary>
    /// Tests the command: places are saved up to the limit, deleted by their position in the list, and keep their numbers for old buttons.
    /// </summary>
    [Test]
    public async Task PlacesAreSavedByCommandAsync()
    {
        var player = await this.CreateHunterAsync().ConfigureAwait(false);
        for (byte i = 1; i <= 6; i++)
        {
            player.Position = new Point((byte)(HuntingGround.X + i), HuntingGround.Y);
            await this.SendCommandAsync(player, i switch { 1 => "/addspot", 2 => "/spot add Good place 2", _ => $"/addspot  Good place {i}" }).ConfigureAwait(false);
        }

        await this._plugIn.HandleCommandAsync(player, "/spot del 2").ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(player, "/spot del 9").ConfigureAwait(false);
        await this.SendCommandAsync(player, "/addspot New").ConfigureAwait(false);
        await this.SendCommandAsync(player, "/spot").ConfigureAwait(false);

        var places = (await this.GetInfoAsync().ConfigureAwait(false)).Places;
        Assert.That(places.Select(place => (place.Number, place.Name)), Is.EqualTo(new[]
        {
            (0, "Dungeon"),
            (1, "Dungeon"),
            (3, "Good place 3"),
            (4, "Good place 4"),
            (5, "Good place 5"),
            (6, "New"),
        }));
        Assert.That((await this.RequestAsync(2).ConfigureAwait(false)).Result, Is.EqualTo(FarmReturnResult.UnknownPlace), "the button of an old message");
        var messages = GetMessages(player);
        Assert.That(messages.Count(message => message.StartsWith("Spot saved")), Is.EqualTo(6));
        Assert.That(messages, Has.Some.EqualTo("You can save 5 spots. Delete one first: /spot del (number)"));
        Assert.That(messages, Has.Some.EqualTo("Spot deleted: Good place 2."));
        Assert.That(messages, Has.Some.EqualTo("There is no spot with this number. See /spot"));
        Assert.That(messages, Has.Some.EqualTo("5. New - Dungeon (106, 50)"));
    }

    /// <summary>
    /// Tests that a place in a town, in an event or without a warp can't be saved.
    /// </summary>
    /// <param name="isSafezone">If set to <c>true</c>, the character is in the town; otherwise, there is no warp.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async Task UselessPlaceIsNotSavedAsync(bool isSafezone)
    {
        var player = await this.CreateHunterAsync().ConfigureAwait(false);
        if (isSafezone)
        {
            player.CurrentMap!.Terrain.SafezoneMap[player.Position.X, player.Position.Y] = true;
        }
        else
        {
            this._game.Configuration.WarpList.Single().IsWarpable = false;
        }

        await this.SendCommandAsync(player, "/addspot").ConfigureAwait(false);

        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).Places.Select(place => place.Number), Is.EqualTo(new[] { 0 }));
        Assert.That(GetMessages(player).Last(), Does.StartWith("You can only save a place outside of towns"));
    }

    /// <summary>
    /// Tests that the command turns the automatic return only on for an account which has it.
    /// </summary>
    [Test]
    public async Task AutomaticReturnIsSwitchedByCommandAsync()
    {
        var player = await this.CreateHunterAsync().ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(player, "/spot auto").ConfigureAwait(false);
        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).IsAutomatic, Is.False);
        Assert.That(GetMessages(player).Last(), Does.Contain("website"));

        await this.UnlockAsync(player).ConfigureAwait(false);
        await this._plugIn.HandleCommandAsync(player, "/spot auto").ConfigureAwait(false);
        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).IsAutomatic, Is.True);
        await this._plugIn.HandleCommandAsync(player, "/spot auto").ConfigureAwait(false);
        Assert.That((await this.GetInfoAsync().ConfigureAwait(false)).IsAutomatic, Is.False);
    }

    /// <summary>
    /// Tests that everything is known after a restart, also the used time and returns.
    /// </summary>
    [Test]
    public async Task EverythingIsKnownAfterRestartAsync()
    {
        var player = await this.CreateDeadHunterAsync().ConfigureAwait(false);
        await this.RequestAsync().ConfigureAwait(false);
        await this.ArriveAsync(player).ConfigureAwait(false);
        await this.SendCommandAsync(player, "/addspot Mine").ConfigureAwait(false);
        var before = await this.GetInfoAsync().ConfigureAwait(false);

        var restarted = this.CreatePlugIn();
        var after = (await restarted.GetInfosAsync(this._game, LoginName).ConfigureAwait(false)).Single();

        Assert.That(after.Places, Is.EqualTo(before.Places));
        Assert.That((after.FreeReturnsLeft, after.CharacterName, after.ServerId), Is.EqualTo((2, CharacterName, this._game.Id)));
    }

    /// <summary>
    /// Tests that a damaged file isn't lost and doesn't stop the server.
    /// </summary>
    [Test]
    public async Task DamagedFileIsKeptAsideAsync()
    {
        Directory.CreateDirectory(this._directory);
        await File.WriteAllTextAsync(Path.Combine(this._directory, "farm-return.json"), "{\"Characters\":[").ConfigureAwait(false);

        var player = await this.CreateHunterAsync().ConfigureAwait(false);
        await this.SendCommandAsync(player, "/addspot").ConfigureAwait(false);

        Assert.That(Directory.GetFiles(this._directory).Select(Path.GetFileName), Has.Some.Contains("damaged"));
        Assert.That((await this.CreatePlugIn().GetInfosAsync(this._game, LoginName).ConfigureAwait(false)).Single().Places, Has.Count.EqualTo(2));
    }

    /// <summary>
    /// Tests that only a hunting place is remembered: neither the town nor where the player walks around by hand.
    /// </summary>
    [Test]
    public async Task OnlyHuntingPlaceIsRememberedAsync()
    {
        var player = await this.CreateHunterAsync().ConfigureAwait(false);
        await player.MuHelper.StopAsync().ConfigureAwait(false);
        player.Position = new Point(200, 200);
        await this.RunAsync(10).ConfigureAwait(false);

        var info = await this.GetInfoAsync().ConfigureAwait(false);
        Assert.That(info.State, Is.EqualTo(FarmCharacterState.Idle));
        Assert.That(info.Places.Single() is { X: 100, Y: 50, Name: "Dungeon", Number: FarmReturnPlace.LastPlaceNumber }, Is.True);

        // Who played by hand for a while doesn't get back after a death.
        this._time.Advance(TimeSpan.FromHours(1));
        await this.UnlockAsync(player).ConfigureAwait(false);
        await this._plugIn.TrySetAutomaticAsync(this._game, LoginName, CharacterName, true).ConfigureAwait(false);
        Assert.That(this._plugIn.OnDeath(player, false).ReturnsInSeconds, Is.Null);
    }

    /// <summary>
    /// Tests that the message about a death says that the character comes back, and that it's sent although the last one was a moment ago.
    /// </summary>
    [Test]
    public async Task DeathMessageNamesReturnAsync()
    {
        var notifications = new CharacterNotificationsPlugIn { Configuration = new CharacterNotificationsConfiguration { DirectoryPath = string.Empty } };
        var player = await this.CreateAutomaticHunterAsync().ConfigureAwait(false);
        for (var i = 0; i < 4; i++)
        {
            await player.MuHelper.StopAsync().ConfigureAwait(false);
            player.Attributes!.AddElement(HelperIsActive, Stats.IsMuHelperActive);
            await notifications.AttackableGotKilledAsync(player, null).ConfigureAwait(false);
            player.Attributes.RemoveElement(HelperIsActive, Stats.IsMuHelperActive);
        }

        Assert.That(this._events.OfType<CharacterDiedEvent>().Select(e => e.ReturnsInSeconds), Is.EqualTo(new int?[] { 10, 10, 10 }), "the fourth one is within 5 minutes and doesn't return");
    }

    /// <summary>
    /// Tests that a player who hunted hears about the messages in Telegram after a death, once a day, unless the account is linked.
    /// </summary>
    /// <param name="isLinked">If set to <c>true</c>, the account is linked.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async Task PlayerHearsAboutTelegramAsync(bool isLinked)
    {
        this._plugIn.Configuration!.ShowHint = true;
        var player = await this.CreateHunterAsync().ConfigureAwait(false);
        if (isLinked)
        {
            var links = new GameLogic.AccountLinking.AccountLinkService(() => this._game.PersistenceContextProvider.CreateNewPlayerContext(this._game.Configuration));
            var code = await links.CreateCodeAsync(Persistence.ObjectExtensions.GetId(player.Account!), GameLogic.AccountLinking.AccountLinkService.TelegramProvider, CharacterName).ConfigureAwait(false);
            Assert.That(await links.LinkAsync(GameLogic.AccountLinking.AccountLinkService.TelegramProvider, code, "en-1", "42").ConfigureAwait(false), Is.Not.Null);
        }

        for (var i = 0; i < 2; i++)
        {
            await this.DieAsync(player).ConfigureAwait(false);
            await this.RunAsync(30).ConfigureAwait(false);
            player.Position = HuntingGround;
            await player.MuHelper.TryStartAsync().ConfigureAwait(false);
        }

        Assert.That(GetMessages(player).Count(message => message.Contains("Telegram")), Is.EqualTo(isLinked ? 0 : 1));
    }

    private static readonly AttributeSystem.IElement HelperIsActive = new AttributeSystem.ConstantElement(1);

    private static IReadOnlyList<string> GetMessages(Player player)
        => Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!).Invocations.Select(invocation => (string)invocation.Arguments[0]).ToList();

    /// <summary>
    /// Gets the places to which the game client had to walk.
    /// </summary>
    private static IReadOnlyList<Point> GetWalks(Player player)
        => Mock.Get(player.ViewPlugIns.GetPlugIn<IAutoWalkPlugIn>()!).Invocations.Select(invocation => (Point)invocation.Arguments[1]).ToList();

    private FarmReturnPlugIn CreatePlugIn() => new()
    {
        Configuration = new FarmReturnConfiguration { DirectoryPath = this._directory },
        Clock = this._time,
    };

    private IEnumerable<CharacterReturnedToFarmEvent> GetReturns() => this._events.OfType<CharacterReturnedToFarmEvent>();

    private ValueTask SendCommandAsync(Player player, string command)
        => this._game.PlugInManager.GetStrategy<IChatCommandPlugIn>(command.Split(' ')[0])!.HandleCommandAsync(player, command);

    private ValueTask<FarmReturnAnswer> RequestAsync(int placeNumber = FarmReturnPlace.LastPlaceNumber, bool evenIfHunting = false)
        => this._plugIn.RequestReturnAsync(this._game, LoginName, CharacterName, placeNumber, evenIfHunting);

    private async Task<FarmReturnInfo> GetInfoAsync()
        => (await this._plugIn.GetInfosAsync(this._game, LoginName).ConfigureAwait(false)).Single();

    /// <summary>
    /// Creates a player whose character hunts with the MU Helper.
    /// </summary>
    private async Task<Player> CreateHunterAsync(AccountState state = AccountState.Normal, bool hasSettings = true, string loginName = LoginName, string characterName = CharacterName)
    {
        Character character;
        Account account;
        using (var context = this._game.PersistenceContextProvider.CreateNewPlayerContext(this._game.Configuration))
        {
            account = context.CreateNew<Account>();
            account.LoginName = loginName;
            account.State = state;
            character = context.CreateNew<Character>();
            character.Name = characterName;
            character.CharacterClass = context.CreateNew<CharacterClass>();
            character.CharacterClass.HomeMap = this._game.Configuration.Maps.Single();
            character.CharacterClass.StatAttributes.Add(context.CreateNew<StatAttributeDefinition>(Stats.Level, 100f, false));
            character.CharacterClass.StatAttributes.Add(context.CreateNew<StatAttributeDefinition>(Stats.CurrentHealth, 1000f, false));
            character.CharacterClass.BaseAttributeValues.Add(context.CreateNew<AttributeSystem.ConstValueAttribute>(1000f, Stats.MaximumHealth, AttributeSystem.AggregateType.AddRaw));
            character.Attributes.Add(context.CreateNew<AttributeSystem.StatAttribute>(Stats.Level, 100f));
            character.Attributes.Add(context.CreateNew<AttributeSystem.StatAttribute>(Stats.CurrentHealth, 1000f));
            character.CurrentMap = character.CharacterClass.HomeMap;
            character.PositionX = HuntingGround.X;
            character.PositionY = HuntingGround.Y;
            character.Inventory = context.CreateNew<ItemStorage>();
            character.Inventory.Money = Money;
            character.MuHelperConfiguration = hasSettings ? new byte[257] : null;
            account.Characters.Add(character);
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        var player = await PlayerTestHelper.CreatePlayerAsync(this._game, character).ConfigureAwait(false);
        player.Account = account;
        await this._game.AddPlayerAsync(player).ConfigureAwait(false);
        this._game.PlayersByCharacterName[characterName] = player;
        player.Position = HuntingGround;
        player.MuHelperSettings = MuHelperSettingsSerializer.TryDeserialize(new byte[257]);
        Assert.That(await player.MuHelper.TryStartAsync().ConfigureAwait(false), Is.True);
        await this.RunAsync(5).ConfigureAwait(false);
        return player;
    }

    /// <summary>
    /// Creates a player whose character died while it hunted and is back in the town.
    /// </summary>
    private async Task<Player> CreateDeadHunterAsync(AccountState state = AccountState.Normal, bool hasSettings = true)
    {
        var player = await this.CreateHunterAsync(state, hasSettings).ConfigureAwait(false);
        await this.DieAsync(player).ConfigureAwait(false);
        player.Money = Money;
        return player;
    }

    private async Task<Player> CreateAutomaticHunterAsync()
    {
        var player = await this.CreateHunterAsync().ConfigureAwait(false);
        await this.UnlockAsync(player).ConfigureAwait(false);
        Assert.That(await this._plugIn.TrySetAutomaticAsync(this._game, LoginName, CharacterName, true).ConfigureAwait(false), Is.True);
        return player;
    }

    /// <summary>
    /// Lets the hunting character die and respawn in the town.
    /// </summary>
    private async Task<FarmDeathOutcome> DieAsync(Player player, bool byPlayer = false)
    {
        var outcome = this._plugIn.OnDeath(player, byPlayer);
        await player.MuHelper.StopAsync().ConfigureAwait(false);
        player.Position = Town;
        return outcome;
    }

    /// <summary>
    /// Lets the character leave, and the client load the map and walk to the hunting ground or another place.
    /// </summary>
    private async Task ArriveAsync(Player player, Point? place = null)
    {
        await this.RunAsync(1).ConfigureAwait(false);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.ChangingMap));
        await player.ClientReadyAfterMapChangeAsync().ConfigureAwait(false);
        await this.RunAsync(3).ConfigureAwait(false);
        player.Position = place ?? HuntingGround;
        await this.RunAsync(1).ConfigureAwait(false);
    }

    /// <summary>
    /// Waits for characters without a game client, which really walk. The time of the plugin stands still.
    /// </summary>
    private async Task WaitForReturnsAsync(int count)
    {
        for (var i = 0; i < 200 && this.GetReturns().Count() < count; i++)
        {
            await Task.Delay(50).ConfigureAwait(false);
            await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);
        }

        Assert.That(this.GetReturns().Count(), Is.EqualTo(count));
    }

    /// <summary>
    /// Lets the player go, after the character hunted for a while without the game client.
    /// </summary>
    private async Task LeaveAsync(TimeSpan offlineTime)
    {
        foreach (var player in await this._game.GetPlayersAsync().ConfigureAwait(false))
        {
            await player.DisconnectAsync().ConfigureAwait(false);
        }

        await this._loginServer.LogOffAsync(LoginName, 0).ConfigureAwait(false);
        this._plugIn.GetStore(this._game).UpdateAccount(LoginName, account => account with { OfflineTime = offlineTime }, true);
    }

    private async Task UnlockAsync(Player player)
    {
        using var context = this._game.PersistenceContextProvider.CreateNewPlayerContext(this._game.Configuration);
        var account = await context.GetAccountByLoginNameAsync(player.Account!.LoginName).ConfigureAwait(false);
        foreach (var owner in new[] { account!, player.Account! }.Distinct())
        {
            var grant = context.CreateNew<AccountAttributeGrant>();
            grant.Attribute = FarmReturnPlugIn.Status;
            grant.Value = 1;
            owner.AttributeGrants.Add(grant);
        }

        await context.SaveChangesAsync().ConfigureAwait(false);
    }

    private async Task<Account> LoadAccountAsync()
    {
        using var context = this._game.PersistenceContextProvider.CreateNewPlayerContext(this._game.Configuration);
        return (await context.GetAccountByLoginNameAsync(LoginName).ConfigureAwait(false))!;
    }

    /// <summary>
    /// Runs the plugin every second.
    /// </summary>
    private async Task RunAsync(int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            this._time.Advance(TimeSpan.FromSeconds(1));
            await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);
        }
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

        /// <summary>
        /// Gets the current time in UTC.
        /// </summary>
        public DateTime UtcNow => this._now.UtcDateTime;

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => this._now;

        /// <summary>
        /// Lets time pass.
        /// </summary>
        /// <param name="time">The time.</param>
        public void Advance(TimeSpan time) => this._now += time;
    }
}
