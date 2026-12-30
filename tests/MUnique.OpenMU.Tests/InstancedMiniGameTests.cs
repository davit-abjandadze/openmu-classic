// <copyright file="InstancedMiniGameTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.PlayerActions.Character;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Tests for the instanced mini games (Devil Square and Blood Castle in instances): the daily limit,
/// the tier selection, the party checks, the level sync, the scaling and the slots.
/// </summary>
[TestFixture]
public class InstancedMiniGameTests
{
    /// <summary>
    /// The time zone of the classic server, Asia/Tbilisi (UTC+4, without daylight saving time).
    /// It's created here, so the tests don't depend on the time zone database of the machine.
    /// </summary>
    private static readonly TimeZoneInfo Tbilisi = TimeZoneInfo.CreateCustomTimeZone("Test/Tbilisi", TimeSpan.FromHours(4), "Tbilisi", "Tbilisi");

    /// <summary>
    /// Tests that the day changes at midnight in Tbilisi (20:00 UTC), not at midnight UTC.
    /// </summary>
    [Test]
    public void DayChangesAtMidnightInTbilisi()
    {
        var beforeMidnight = MiniGameDailyEntry.GetDay(Tbilisi, new DateTime(2026, 11, 26, 19, 59, 59, DateTimeKind.Utc));
        var atMidnight = MiniGameDailyEntry.GetDay(Tbilisi, new DateTime(2026, 11, 26, 20, 0, 0, DateTimeKind.Utc));
        var utcMidnight = MiniGameDailyEntry.GetDay(Tbilisi, new DateTime(2026, 11, 27, 0, 0, 0, DateTimeKind.Utc));

        Assert.That(atMidnight, Is.EqualTo(beforeMidnight + 1));
        Assert.That(utcMidnight, Is.EqualTo(atMidnight));
    }

    /// <summary>
    /// Tests that an entry counts for the rest of the day in Tbilisi and that the limit resets at its midnight:
    /// the stored day of the last entry is compared with the current day.
    /// </summary>
    [Test]
    public void DailyLimitResetsAtMidnightInTbilisi()
    {
        // Entered at 13:05 in Tbilisi.
        var storedEntryDay = MiniGameDailyEntry.GetDay(Tbilisi, new DateTime(2026, 11, 26, 9, 5, 0, DateTimeKind.Utc));

        // 22:00 in Tbilisi: still the same day, so the attempt is used up.
        Assert.That(MiniGameDailyEntry.HasEnteredOnDay(storedEntryDay, MiniGameDailyEntry.GetDay(Tbilisi, new DateTime(2026, 11, 26, 18, 0, 0, DateTimeKind.Utc))), Is.True);

        // 00:00:01 in Tbilisi on the next day: available again.
        Assert.That(MiniGameDailyEntry.HasEnteredOnDay(storedEntryDay, MiniGameDailyEntry.GetDay(Tbilisi, new DateTime(2026, 11, 26, 20, 0, 1, DateTimeKind.Utc))), Is.False);

        // A character which never entered has no stored day.
        Assert.That(MiniGameDailyEntry.HasEnteredOnDay(0, storedEntryDay), Is.False);
    }

    /// <summary>
    /// Tests that the entry of one character uses up the attempt of the whole account for this event and day,
    /// but neither the one of the other events nor the one of the next day.
    /// </summary>
    /// <param name="type">The type of the entered mini game.</param>
    [TestCase(MiniGameType.DevilSquare)]
    [TestCase(MiniGameType.BloodCastle)]
    [TestCase(MiniGameType.ChaosCastle)]
    public async ValueTask EntryOfOtherCharacterCountsForAccountAsync(MiniGameType type)
    {
        var utcNow = new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var other = CreateCharacterWithEntryDays();
        Mock.Get(player.Account!).Setup(a => a.Characters).Returns(new List<Character> { player.SelectedCharacter!, other });
        Assert.That(MiniGameDailyEntry.HasEnteredToday(player, type, utcNow), Is.False);

        SetEntryDay(other, type, MiniGameDailyEntry.GetDay(player.GameContext.ServerTimeZone, utcNow));

        foreach (var limitedType in new[] { MiniGameType.DevilSquare, MiniGameType.BloodCastle, MiniGameType.ChaosCastle })
        {
            Assert.That(MiniGameDailyEntry.HasEnteredToday(player, limitedType, utcNow), Is.EqualTo(limitedType == type), limitedType.ToString());
        }

        Assert.That(MiniGameDailyEntry.HasEnteredToday(player, type, utcNow.AddDays(1)), Is.False);
    }

    /// <summary>
    /// Tests that a character of another account doesn't use up the attempt.
    /// </summary>
    [Test]
    public async ValueTask EntryOfOtherAccountDoesNotCountAsync()
    {
        var utcNow = new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var otherPlayer = await PlayerTestHelper.CreatePlayerAsync(player.GameContext).ConfigureAwait(false);
        var otherCharacter = CreateCharacterWithEntryDays();
        SetEntryDay(otherCharacter, MiniGameType.DevilSquare, MiniGameDailyEntry.GetDay(player.GameContext.ServerTimeZone, utcNow));
        Mock.Get(player.Account!).Setup(a => a.Characters).Returns(new List<Character> { player.SelectedCharacter! });
        Mock.Get(otherPlayer.Account!).Setup(a => a.Characters).Returns(new List<Character> { otherCharacter });

        Assert.That(MiniGameDailyEntry.HasEnteredToday(otherPlayer, MiniGameType.DevilSquare, utcNow), Is.True);
        Assert.That(MiniGameDailyEntry.HasEnteredToday(player, MiniGameType.DevilSquare, utcNow), Is.False);
    }

    /// <summary>
    /// Tests that deleting the character which entered the event doesn't give the attempt back,
    /// and that an older entry of the deleted character doesn't replace a newer one.
    /// </summary>
    [Test]
    public async ValueTask DeletedCharacterKeepsAttemptUsedUpAsync()
    {
        var utcNow = new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var today = MiniGameDailyEntry.GetDay(player.GameContext.ServerTimeZone, utcNow);
        var deleted = CreateCharacterWithEntryDays();
        deleted.Name = "Deleted";
        var remaining = CreateCharacterWithEntryDays();
        SetEntryDay(deleted, MiniGameType.DevilSquare, today);
        SetEntryDay(deleted, MiniGameType.BloodCastle, today - 1);
        SetEntryDay(remaining, MiniGameType.BloodCastle, today);
        Mock.Get(player.Account!).Setup(a => a.Characters).Returns(new List<Character> { deleted, remaining });
        player.Account!.SecurityCode = "1234";
        await player.PlayerState.TryAdvanceToAsync(PlayerState.CharacterSelection).ConfigureAwait(false);

        await new DeleteCharacterAction().DeleteCharacterAsync(player, deleted.Name, "1234").ConfigureAwait(false);

        Assert.That(player.Account.Characters, Is.EqualTo(new[] { remaining }));
        Assert.That(MiniGameDailyEntry.HasEnteredToday(player, MiniGameType.DevilSquare, utcNow), Is.True);
        Assert.That(MiniGameDailyEntry.HasEnteredToday(player, MiniGameType.BloodCastle, utcNow), Is.True);
        Assert.That(MiniGameDailyEntry.HasEnteredToday(player, MiniGameType.ChaosCastle, utcNow), Is.False);
    }

    /// <summary>
    /// Tests that the devil square, the blood castle and the chaos castle are limited independently, and other events not at all.
    /// </summary>
    [Test]
    public void DevilSquareAndBloodCastleHaveSeparateEntryDays()
    {
        Assert.That(MiniGameEntryStats.GetEntryDayAttribute(MiniGameType.DevilSquare), Is.Not.Null);
        Assert.That(MiniGameEntryStats.GetEntryDayAttribute(MiniGameType.BloodCastle), Is.Not.Null);
        Assert.That(MiniGameEntryStats.GetEntryDayAttribute(MiniGameType.DevilSquare), Is.Not.EqualTo(MiniGameEntryStats.GetEntryDayAttribute(MiniGameType.BloodCastle)));
        Assert.That(MiniGameEntryStats.GetEntryDayAttribute(MiniGameType.ChaosCastle), Is.Not.Null);
        Assert.That(MiniGameEntryStats.All.Distinct().Count(), Is.EqualTo(3));
        Assert.That(MiniGameEntryStats.GetEntryDayAttribute(MiniGameType.IllusionTemple), Is.Null);
    }

    /// <summary>
    /// Tests that the tier is selected by the level window of the character.
    /// </summary>
    /// <param name="level">The level of the character.</param>
    /// <param name="expectedTier">The expected tier; 0 for none.</param>
    [TestCase(9, 0)]
    [TestCase(10, 1)]
    [TestCase(50, 1)]
    [TestCase(60, 1)]
    [TestCase(61, 2)]
    [TestCase(180, 3)]
    [TestCase(181, 4)]
    [TestCase(300, 5)]
    [TestCase(360, 6)]
    [TestCase(361, 7)]
    [TestCase(400, 7)]
    [TestCase(450, 7)]
    public void TierIsSelectedByLevel(int level, int expectedTier)
    {
        var tier = InstancedMiniGameEntryRules.SelectTier(CreateTiers(), level, false);

        Assert.That(tier?.GameLevel ?? 0, Is.EqualTo(expectedTier));
    }

    /// <summary>
    /// Tests that a party plays the tier of its lowest member.
    /// </summary>
    [Test]
    public void PartyPlaysTierOfLowestMember()
    {
        var tiers = CreateTiers();
        var candidates = new[]
        {
            CreateCandidate("High", 380, tiers),
            CreateCandidate("Low", 50, tiers),
            CreateCandidate("Middle", 200, tiers),
        };

        Assert.That(InstancedMiniGameEntryRules.SelectPartyTier(candidates)?.GameLevel, Is.EqualTo(1));
    }

    /// <summary>
    /// Tests that nobody enters when one member of the party doesn't meet a requirement, and that the leader learns who and why.
    /// </summary>
    [Test]
    public void OneFailingMemberBlocksTheWholeParty()
    {
        var tiers = CreateTiers();
        var candidates = new[]
        {
            CreateCandidate("Leader", 100, tiers),
            CreateCandidate("Ready", 120, tiers),
            CreateCandidate("Tired", 110, tiers) with { HasEnteredToday = true },
        };

        var refusals = InstancedMiniGameEntryRules.Validate(candidates);

        Assert.That(refusals, Is.EqualTo(new[] { ("Tired", InstancedEntryRefusal.AlreadyEnteredToday) }));
    }

    /// <summary>
    /// Tests the reasons of each failed requirement.
    /// </summary>
    [Test]
    public void EachRequirementHasItsReason()
    {
        var tiers = CreateTiers();
        var ready = CreateCandidate("Member", 100, tiers);

        Assert.That(InstancedMiniGameEntryRules.GetRefusal(ready), Is.EqualTo(InstancedEntryRefusal.None));
        Assert.That(InstancedMiniGameEntryRules.GetRefusal(ready with { IsOnline = false }), Is.EqualTo(InstancedEntryRefusal.Offline));
        Assert.That(InstancedMiniGameEntryRules.GetRefusal(ready with { IsAlive = false }), Is.EqualTo(InstancedEntryRefusal.Dead));
        Assert.That(InstancedMiniGameEntryRules.GetRefusal(ready with { IsNearLeader = false }), Is.EqualTo(InstancedEntryRefusal.TooFarAway));
        Assert.That(InstancedMiniGameEntryRules.GetRefusal(ready with { IsInOtherEvent = true }), Is.EqualTo(InstancedEntryRefusal.InOtherEvent));
        Assert.That(InstancedMiniGameEntryRules.GetRefusal(ready with { IsPlayerKiller = true }), Is.EqualTo(InstancedEntryRefusal.PlayerKiller));
        Assert.That(InstancedMiniGameEntryRules.GetRefusal(ready with { Tier = null }), Is.EqualTo(InstancedEntryRefusal.LevelTooLow));
        Assert.That(InstancedMiniGameEntryRules.GetRefusal(ready with { IsDailyLimitTracked = false }), Is.EqualTo(InstancedEntryRefusal.NotTracked));
        Assert.That(InstancedMiniGameEntryRules.GetRefusal(ready with { HasEnteredToday = true }), Is.EqualTo(InstancedEntryRefusal.AlreadyEnteredToday));
    }

    /// <summary>
    /// Tests that a party in which all members meet the requirements can enter.
    /// </summary>
    [Test]
    public void ReadyPartyCanEnter()
    {
        var tiers = CreateTiers();
        var candidates = new[] { CreateCandidate("Leader", 100, tiers), CreateCandidate("Member", 300, tiers) };

        Assert.That(InstancedMiniGameEntryRules.Validate(candidates), Is.Empty);
    }

    /// <summary>
    /// Tests that the level sync weakens a character above the maximum level of the tier,
    /// and that removing it restores every attribute exactly.
    /// </summary>
    [Test]
    public void LevelSyncIsRestoredWhenRemoved()
    {
        var attributes = CreatePlayerLikeAttributes();
        var before = MiniGameLevelSync.SyncedAttributes.ToDictionary(a => a, a => attributes[a]);

        var factor = MiniGameLevelSync.CalculateFactor(400, 60);
        var sync = MiniGameLevelSync.Apply(attributes, factor);

        Assert.That(sync, Is.Not.Null);
        Assert.That(factor, Is.EqualTo(0.15f).Within(0.0001f));
        Assert.That(attributes[Stats.MaximumHealth], Is.EqualTo(before[Stats.MaximumHealth] * factor).Within(0.01f));
        Assert.That(attributes[Stats.MaximumPhysBaseDmg], Is.EqualTo(before[Stats.MaximumPhysBaseDmg] * factor).Within(0.01f));
        Assert.That(attributes[Stats.CurrentHealth], Is.LessThanOrEqualTo(attributes[Stats.MaximumHealth]));

        sync!.Remove();

        foreach (var (attribute, value) in before)
        {
            Assert.That(attributes[attribute], Is.EqualTo(value).Within(0.001f), attribute.Designation);
        }
    }

    /// <summary>
    /// Tests that a character within the level window isn't weakened, and that attributes without a value don't get one.
    /// </summary>
    [Test]
    public void LevelSyncOnlyWeakensCharactersAboveTheWindow()
    {
        Assert.That(MiniGameLevelSync.CalculateFactor(60, 60), Is.EqualTo(1));
        Assert.That(MiniGameLevelSync.CalculateFactor(20, 60), Is.EqualTo(1));
        Assert.That(MiniGameLevelSync.Apply(CreatePlayerLikeAttributes(), 1), Is.Null);

        var attributes = CreatePlayerLikeAttributes();
        var sync = MiniGameLevelSync.Apply(attributes, 0.5f);
        Assert.That(attributes[Stats.MinimumWizBaseDmg], Is.Zero);
        sync?.Remove();
    }

    /// <summary>
    /// Tests that the scaling for a group size is the configured one, and the biggest one for bigger groups.
    /// </summary>
    [Test]
    public void ScalingIsFoundByPlayerCount()
    {
        var scalings = InstancedMiniGameStartConfiguration.CreateDefaultPartySizeScalings();

        Assert.That(PartySizeScaling.Find(scalings, 1).MonsterCountFactor, Is.EqualTo(0.6));
        Assert.That(PartySizeScaling.Find(scalings, 1).RewardFactor, Is.EqualTo(1.5));
        Assert.That(PartySizeScaling.Find(scalings, 3).MonsterHealthFactor, Is.EqualTo(1.0));
        Assert.That(PartySizeScaling.Find(scalings, 5).MonsterHealthFactor, Is.EqualTo(1.2));
        Assert.That(PartySizeScaling.Find(scalings, 8).MonsterCountFactor, Is.EqualTo(1.3));
        Assert.That(PartySizeScaling.Find(null, 2), Is.SameAs(PartySizeScaling.Neutral));
    }

    /// <summary>
    /// Tests that the number of event monsters is scaled, but every spawn keeps at least one monster (e.g. a boss).
    /// </summary>
    [Test]
    public void SpawnQuantityIsScaledButKeepsBosses()
    {
        var map = new GameMap(new GameMapDefinition(), TimeSpan.FromMinutes(1), 8);
        map.SpawnQuantityFactor = 0.6;

        Assert.That(map.GetEventSpawnQuantity(new MonsterSpawnArea { Quantity = 10 }), Is.EqualTo(6));
        Assert.That(map.GetEventSpawnQuantity(new MonsterSpawnArea { Quantity = 1 }), Is.EqualTo(1));

        map.SpawnQuantityFactor = 1.3;
        Assert.That(map.GetEventSpawnQuantity(new MonsterSpawnArea { Quantity = 10 }), Is.EqualTo(13));
    }

    /// <summary>
    /// Tests that the start is announced once at each configured time before it.
    /// </summary>
    [Test]
    public async Task UpcomingStartIsAnnouncedFiveAndTwoMinutesBeforeAsync()
    {
        var (contextMock, notifications) = CreateAnnouncingContext(new GameConfiguration());
        var plugIn = new TestInstancedStartPlugIn(contextMock.Object)
        {
            Configuration = new DevilSquareStartConfiguration
            {
                Timetable = [new TimeOnly(13, 0)],
                AnnouncementLeadTimes = [TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(2)],
                UpcomingMessage = "Opens in {0}",
            },
        };

        // The server time zone is Tbilisi, so 13:00 is 09:00 UTC.
        var day = new DateTime(2026, 11, 26, 0, 0, 0, DateTimeKind.Utc);
        await plugIn.AnnounceUpcomingStartAsync(contextMock.Object, day.Add(new TimeSpan(8, 54, 59))).ConfigureAwait(false);
        await plugIn.AnnounceUpcomingStartAsync(contextMock.Object, day.Add(new TimeSpan(8, 55, 0))).ConfigureAwait(false);
        await plugIn.AnnounceUpcomingStartAsync(contextMock.Object, day.Add(new TimeSpan(8, 55, 1))).ConfigureAwait(false);
        await plugIn.AnnounceUpcomingStartAsync(contextMock.Object, day.Add(new TimeSpan(8, 58, 0))).ConfigureAwait(false);
        await plugIn.AnnounceUpcomingStartAsync(contextMock.Object, day.Add(new TimeSpan(8, 59, 0))).ConfigureAwait(false);

        Assert.That(notifications, Is.EqualTo(new[] { "Opens in 5", "Opens in 2" }));
    }

    /// <summary>
    /// Tests that a start opens a slot for instanced definitions, which keeps the event active
    /// and is announced, and that the slot isn't open after its entrance duration.
    /// </summary>
    [Test]
    public async Task StartOpensSlotForInstancedDefinitionsAsync()
    {
        var mapDefinition = new GameMapDefinition { Number = 9, IsActive = true };
        var definition = new MiniGameDefinition
        {
            Type = MiniGameType.DevilSquare,
            GameLevel = 1,
            MapCreationPolicy = MiniGameMapCreationPolicy.OnePerParty,
            Entrance = new ExitGate { Map = mapDefinition },
        };
        var configurationMock = new Mock<GameConfiguration>();
        configurationMock.SetupGet(c => c.MiniGameDefinitions).Returns(new List<MiniGameDefinition> { definition });
        var (contextMock, notifications) = CreateAnnouncingContext(configurationMock.Object);
        var plugIn = new TestInstancedStartPlugIn(contextMock.Object)
        {
            Configuration = new DevilSquareStartConfiguration
            {
                EntranceDuration = TimeSpan.FromMinutes(5),
                EntranceOpenedMessage = "Open for {0}",
            },
        };

        Assert.That(plugIn.IsInstanced(contextMock.Object), Is.True);
        Assert.That(plugIn.GetOpenSlot(contextMock.Object), Is.Null);

        await plugIn.StartForTestAsync().ConfigureAwait(false);

        var slot = plugIn.GetOpenSlot(contextMock.Object);
        Assert.That(slot, Is.Not.Null);
        Assert.That(slot!.EntranceClosesUtc - slot.StartUtc, Is.EqualTo(TimeSpan.FromMinutes(5)));
        Assert.That(slot.IsEntranceOpen(slot.EntranceClosesUtc), Is.False);
        Assert.That(plugIn.IsEventActive(contextMock.Object), Is.True);
        Assert.That(notifications, Is.EqualTo(new[] { "Open for 5" }));

        await plugIn.DisposeRunningGamesAsync(contextMock.Object).ConfigureAwait(false);
        Assert.That(plugIn.GetOpenSlot(contextMock.Object), Is.Null);
    }

    /// <summary>
    /// Tests that the slot limits the number of its instances.
    /// </summary>
    [Test]
    public void SlotLimitsItsInstances()
    {
        var slot = new InstancedMiniGameSlot(MiniGameType.BloodCastle, new BloodCastleStartConfiguration { MaximumInstancesPerSlot = 2 }, DateTime.UtcNow);

        Assert.That(slot.TryReserveInstance(), Is.True);
        Assert.That(slot.TryReserveInstance(), Is.True);
        Assert.That(slot.TryReserveInstance(), Is.False);

        slot.ReleaseInstance();
        Assert.That(slot.TryReserveInstance(), Is.True);
    }

    /// <summary>
    /// Tests that an event without its own respawn delay, e.g. of a configuration which was stored before the setting existed,
    /// leaves the delays of the monsters as they are.
    /// </summary>
    [Test]
    public void RespawnDelayIsOptional()
    {
        Assert.That(new DevilSquareStartConfiguration().EffectiveMonsterRespawnDelay, Is.Null);
        Assert.That(new DevilSquareStartConfiguration { MonsterRespawnDelay = TimeSpan.FromSeconds(-1) }.EffectiveMonsterRespawnDelay, Is.Null);
        Assert.That(new BloodCastleStartConfiguration { MonsterRespawnDelay = TimeSpan.FromSeconds(5) }.EffectiveMonsterRespawnDelay, Is.EqualTo(TimeSpan.FromSeconds(5)));
    }

    /// <summary>
    /// Tests that the members of a shared instance grow with every group which entered it, without duplicates.
    /// </summary>
    [Test]
    public void SharedInstanceCollectsTheMembersOfAllGroups()
    {
        var slot = new InstancedMiniGameSlot(MiniGameType.DevilSquare, new DevilSquareStartConfiguration { IsSharedPerTier = true }, DateTime.UtcNow);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var settings = new InstancedMiniGameSettings(slot, [first], PartySizeScaling.Neutral, isShared: true);

        settings.AddMembers([second, first]);

        Assert.That(settings.IsShared, Is.True);
        Assert.That(settings.MemberIds, Is.EquivalentTo(new[] { first, second }));
    }

    private static Character CreateCharacterWithEntryDays()
    {
        var characterMock = new Mock<Character>();
        characterMock.SetupAllProperties();
        characterMock.Setup(c => c.Attributes).Returns(MiniGameEntryStats.All.Select(a => new StatAttribute(a, 0)).ToList());
        return characterMock.Object;
    }

    private static void SetEntryDay(Character character, MiniGameType type, int day)
        => character.Attributes.First(a => a.Definition == MiniGameEntryStats.GetEntryDayAttribute(type)).Value = day;

    private static IReadOnlyList<MiniGameDefinition> CreateTiers()
    {
        var windows = new[] { (10, 60), (61, 120), (121, 180), (181, 240), (241, 300), (301, 360), (361, 400) };
        return windows.Select((w, i) => new MiniGameDefinition
        {
            Type = MiniGameType.DevilSquare,
            GameLevel = (byte)(i + 1),
            MinimumCharacterLevel = w.Item1,
            MaximumCharacterLevel = w.Item2,
            MinimumSpecialCharacterLevel = w.Item1,
            MaximumSpecialCharacterLevel = w.Item2,
        }).ToList();
    }

    private static InstancedEntryCandidate CreateCandidate(string name, int level, IReadOnlyList<MiniGameDefinition> tiers)
    {
        return new InstancedEntryCandidate(
            name,
            level,
            IsOnline: true,
            IsAlive: true,
            IsNearLeader: true,
            IsInOtherEvent: false,
            IsPlayerKiller: false,
            HasEnteredToday: false,
            IsDailyLimitTracked: true,
            InstancedMiniGameEntryRules.SelectTier(tiers, level, false));
    }

    private static AttributeSystem CreatePlayerLikeAttributes()
    {
        var attributes = new AttributeSystem(
            [new StatAttribute(Stats.CurrentHealth, 2000), new StatAttribute(Stats.CurrentMana, 500)],
            [],
            []);
        attributes.AddElement(new ConstantElement(2000), Stats.MaximumHealth);
        attributes.AddElement(new ConstantElement(500), Stats.MaximumMana);
        attributes.AddElement(new ConstantElement(300), Stats.MinimumPhysBaseDmg);
        attributes.AddElement(new ConstantElement(450), Stats.MaximumPhysBaseDmg);
        attributes.AddElement(new ConstantElement(250), Stats.DefenseBase);
        attributes.AddElement(new ConstantElement(1200), Stats.AttackRatePvm);
        attributes.AddElement(new ConstantElement(600), Stats.DefenseRatePvm);
        return attributes;
    }

    private static (Mock<IGameContext> Context, List<string> Notifications) CreateAnnouncingContext(GameConfiguration configuration)
    {
        var contextMock = new Mock<IGameContext>();
        var notifications = new List<string>();
        contextMock.SetupGet(c => c.LoggerFactory).Returns(NullLoggerFactory.Instance);
        contextMock.SetupGet(c => c.Configuration).Returns(configuration);
        contextMock.SetupGet(c => c.ServerTimeZone).Returns(Tbilisi);
        var miniGames = new Mock<IMiniGameManager>();
        miniGames.Setup(m => m.GetRunningMiniGames(It.IsAny<MiniGameType>())).Returns(new List<MiniGameContext>());
        contextMock.SetupGet(c => c.MiniGames).Returns(miniGames.Object);
        contextMock.Setup(c => c.SendGlobalNotificationAsync(It.IsAny<string>()))
            .Callback<string>(notifications.Add)
            .Returns(ValueTask.CompletedTask);
        contextMock.Setup(c => c.SendGlobalNotificationAsync(It.IsAny<LocalizedString>(), It.IsAny<object?[]>()))
            .Callback<LocalizedString, object?[]>((message, arguments) => notifications.Add(string.Format(CultureInfo.InvariantCulture, message.ValueInNeutralLanguage, arguments)))
            .Returns(ValueTask.CompletedTask);
        return (contextMock, notifications);
    }

    /// <summary>
    /// A start plugin of an instanced mini game which exposes the start for tests.
    /// </summary>
    private sealed class TestInstancedStartPlugIn : MiniGameStartBasePlugIn<DevilSquareStartConfiguration, PeriodicTaskGameServerState>
    {
        private readonly IGameContext _context;

        /// <summary>
        /// Initializes a new instance of the <see cref="TestInstancedStartPlugIn"/> class.
        /// </summary>
        /// <param name="context">The context which started states belong to.</param>
        public TestInstancedStartPlugIn(IGameContext context)
        {
            this._context = context;
        }

        /// <inheritdoc />
        public override MiniGameType Key => MiniGameType.DevilSquare;

        /// <inheritdoc />
        public override object CreateDefaultConfig() => new DevilSquareStartConfiguration();

        /// <summary>
        /// Runs the start logic.
        /// </summary>
        /// <returns>The task.</returns>
        public Task StartForTestAsync() => this.OnStartedAsync(this.GetStateByGameContext(this._context)).AsTask();

        /// <inheritdoc />
        protected override PeriodicTaskGameServerState CreateState(IGameContext gameContext) => new(this._context);
    }
}
