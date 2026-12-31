// <copyright file="ClassicEvents.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.MiniGames.Medals;
using MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;
using MUnique.OpenMU.GameLogic.TeamVsTeam;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The events of the classic server: every hour, day and night, one of the free Devil Square, Blood Castle and Chaos Castle starts.
/// All solo players and parties of a tier share the room of the Devil Square and the Blood Castle.
/// They are entered by /joinds, /joinbc and /joincc, as often as the players want.
/// The Team vs Team starts four times a day, but neither in the night nor during the Olympiad; the Golden Invasion once in the evening.
/// </summary>
public static class ClassicEvents
{
    /// <summary>
    /// The maximum number of players in the shared room of a tier. When it's full, another room of the tier is opened.
    /// </summary>
    public const int MaximumPlayersPerRoom = 50;

    /// <summary>
    /// The duration in which the instances of a slot can be entered.
    /// </summary>
    public static readonly TimeSpan EntranceDuration = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The duration of the game of an instance.
    /// </summary>
    public static readonly TimeSpan GameDuration = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The number of monsters of each kind in a wave of the Devil Square, for three players.
    /// It's scaled by the number of players in the room (see <see cref="PartySizeScaling"/>), e.g. 30 for one player.
    /// </summary>
    public const short DevilSquareMonsterQuantity = 50;

    /// <summary>
    /// The highest factor by which the number of players scales the monsters of the Devil Square.
    /// Bigger groups than three players get stronger monsters, but not more of them:
    /// a wave has two kinds of monsters, so there are at most 100 of them.
    /// </summary>
    public const double DevilSquareMaximumMonsterFactor = 1;

    /// <summary>
    /// The delay after which the monsters of the Devil Square respawn while their wave goes on.
    /// </summary>
    /// <remarks>
    /// Many of its monsters also live on the hunting maps, where they respawn after 10 seconds (see <see cref="ClassicMonsterRespawn"/>),
    /// so the delays of the events are settings of the events.
    /// </remarks>
    public static readonly TimeSpan DevilSquareRespawnDelay = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The delay after which the monsters of the Blood Castle respawn. It's longer than in the Devil Square, because they
    /// come back at the same place, so that weaker players still get through to the gate.
    /// </summary>
    public static readonly TimeSpan BloodCastleRespawnDelay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The duration of a whole slot: entrance, countdown, game and exit, with some reserve.
    /// </summary>
    public static readonly TimeSpan SlotDuration = TimeSpan.FromMinutes(25);

    /// <summary>
    /// The times before a start at which it's announced.
    /// </summary>
    public static readonly IReadOnlyList<TimeSpan> AnnouncementLeadTimes = [TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(2)];

    /// <summary>
    /// The former hints about the limit of entries in the announcements of the Devil Square, the Blood Castle and the Chaos Castle.
    /// </summary>
    private static readonly IReadOnlyList<string> FormerEntryLimitTexts = [" (once per day)", " (4 per day per IP)"];

    /// <summary>
    /// The level windows of the Blood Castle tiers 1 to 7, i.e. of the game levels of their definitions.
    /// </summary>
    public static readonly IReadOnlyList<(int Minimum, int Maximum)> BloodCastleTierLevels =
    [
        (10, 60),
        (61, 120),
        (121, 180),
        (181, 240),
        (241, 300),
        (301, 360),
        (361, 400),
    ];

    /// <summary>
    /// The level windows of the Devil Square tiers 1 to 6, i.e. of the game levels of their definitions.
    /// </summary>
    /// <remarks>
    /// The seventh Devil Square came after Season 1: its map and monsters are deactivated by the
    /// <see cref="ClassicContentRestriction"/>. So the sixth tier also covers the levels of the seventh.
    /// </remarks>
    public static readonly IReadOnlyList<(int Minimum, int Maximum)> DevilSquareTierLevels =
    [
        (10, 60),
        (61, 120),
        (121, 180),
        (181, 240),
        (241, 300),
        (301, 400),
    ];

    /// <summary>
    /// The level windows of the Chaos Castle tiers 1 to 6, i.e. of the game levels of their definitions.
    /// </summary>
    /// <remarks>
    /// The seventh Chaos Castle came after Season 1 and requires a master class, so it's deactivated.
    /// Like for the other events, the special characters (e.g. the Magic Gladiator) use the same windows.
    /// </remarks>
    public static readonly IReadOnlyList<(int Minimum, int Maximum)> ChaosCastleTierLevels =
    [
        (10, 60),
        (61, 120),
        (121, 180),
        (181, 240),
        (241, 300),
        (301, 400),
    ];

    /// <summary>
    /// The start times of the Chaos Castle, in the time zone of the server: 02:00, 05:00, ..., 23:00.
    /// </summary>
    public static readonly IReadOnlyList<TimeOnly> ChaosCastleTimes = EveryThirdHour(2);

    /// <summary>
    /// The start times of the Devil Square, in the time zone of the server: 00:00, 03:00, ..., 21:00.
    /// </summary>
    public static readonly IReadOnlyList<TimeOnly> DevilSquareTimes = EveryThirdHour(0);

    /// <summary>
    /// The start times of the Blood Castle, in the time zone of the server: 01:00, 04:00, ..., 22:00.
    /// </summary>
    public static readonly IReadOnlyList<TimeOnly> BloodCastleTimes = EveryThirdHour(1);

    /// <summary>
    /// The start time of the Golden Invasion, in the time zone of the server.
    /// </summary>
    public static readonly TimeOnly GoldenInvasionTime = new(23, 0);

    /// <summary>
    /// The start times of the registration of the Team vs Team, in the time zone of the server: between the hourly events,
    /// neither in the night nor during the Olympiad (20:00 to 23:00).
    /// </summary>
    public static readonly IReadOnlyList<TimeOnly> TeamVsTeamTimes = [new(14, 30), new(17, 30), new(19, 30), new(23, 30)];

    /// <summary>
    /// The parts of the event tickets (group, number) which don't drop from monsters, because the events are free:
    /// the Blood Bone of the Invisibility Cloak and the Devil's Eye and Devil's Key of the Devil's Invitation.
    /// The entrance items of Kalima, the Symbol of Kundun and the Lost Map, don't drop either.
    /// </summary>
    public static readonly IReadOnlyList<(byte Group, short Number)> TicketPartsWithoutDrop =
    [
        (13, 17), // Blood Bone
        (14, 17), // Devil's Eye
        (14, 18), // Devil's Key
        (14, 28), // Lost Map
        (14, 29), // Symbol of Kundun
    ];

    /// <summary>
    /// Adapts the mini game definitions: free tiers by level (six Devil Squares, seven Blood Castles), entered in instances per party, with double experience.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void ApplyToMiniGames(GameConfiguration gameConfiguration)
    {
        Adapt(gameConfiguration, MiniGameType.DevilSquare, DevilSquareTierLevels);
        Adapt(gameConfiguration, MiniGameType.BloodCastle, BloodCastleTierLevels);
        ApplyDevilSquareMonsterQuantity(gameConfiguration);
        ApplyDevilSquareWaveTimes(gameConfiguration);
    }

    /// <summary>
    /// Sets the number of monsters in the waves of the active Devil Squares. The bosses, which spawn once, are kept.
    /// It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void ApplyDevilSquareMonsterQuantity(GameConfiguration gameConfiguration)
    {
        var spawns = gameConfiguration.MiniGameDefinitions
            .Where(d => d.Type == MiniGameType.DevilSquare && d.GameLevel >= 1 && d.GameLevel <= DevilSquareTierLevels.Count)
            .Select(d => d.Entrance?.Map)
            .OfType<GameMapDefinition>()
            .Distinct()
            .SelectMany(map => map.MonsterSpawns)
            .Where(spawn => spawn.SpawnTrigger == SpawnTrigger.AutomaticDuringWave);
        foreach (var spawn in spawns)
        {
            spawn.Quantity = DevilSquareMonsterQuantity;
        }
    }

    /// <summary>
    /// Ends every wave of the active Devil Squares when the next one starts. In the original data they overlap for two minutes,
    /// in which the monsters of both waves respawn, so that there are twice as many as intended.
    /// The boss wave comes in addition to the last wave, so it doesn't end it.
    /// It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void ApplyDevilSquareWaveTimes(GameConfiguration gameConfiguration)
    {
        var devilSquares = gameConfiguration.MiniGameDefinitions
            .Where(d => d.Type == MiniGameType.DevilSquare && d.GameLevel >= 1 && d.GameLevel <= DevilSquareTierLevels.Count);
        foreach (var devilSquare in devilSquares)
        {
            foreach (var wave in devilSquare.SpawnWaves)
            {
                if (devilSquare.SpawnWaves.FirstOrDefault(w => w.WaveNumber == wave.WaveNumber + 1) is { } nextWave
                    && wave.EndTime > nextWave.StartTime)
                {
                    wave.EndTime = nextWave.StartTime;
                }
            }
        }
    }

    /// <summary>
    /// Limits the number of monsters in the Devil Square (see <see cref="DevilSquareMaximumMonsterFactor"/>) in an existing configuration.
    /// Everything else of it stays as it is, also smaller factors which were set by hand.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <remarks>It's replaced in the JSON text for the same reason as in <see cref="ApplyTimetables"/>.</remarks>
    public static void ApplyDevilSquareMonsterLimit(GameConfiguration gameConfiguration)
    {
        if (Find<DevilSquareStartPlugIn>(gameConfiguration) is not { CustomConfiguration: { Length: > 0 } json } plugIn
            || JsonNode.Parse(json) is not JsonObject configuration)
        {
            return;
        }

        // With reference handling, a list is an object with an id and its values.
        var list = configuration[nameof(InstancedMiniGameStartConfiguration.PartySizeScalings)];
        var scalings = list as JsonArray ?? (list as JsonObject)?["$values"] as JsonArray;
        foreach (var scaling in scalings?.OfType<JsonObject>() ?? [])
        {
            if (scaling[nameof(PartySizeScaling.MonsterCountFactor)] is JsonValue factor
                && factor.GetValue<double>() > DevilSquareMaximumMonsterFactor)
            {
                scaling[nameof(PartySizeScaling.MonsterCountFactor)] = DevilSquareMaximumMonsterFactor;
            }
        }

        plugIn.CustomConfiguration = configuration.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Sets the respawn delays of the monsters in the Devil Square and the Blood Castle in an existing configuration.
    /// Everything else of it stays as it is.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <remarks>It's replaced in the JSON text for the same reason as in <see cref="ApplyTimetables"/>.</remarks>
    public static void ApplyMonsterRespawnDelays(GameConfiguration gameConfiguration)
    {
        SetMonsterRespawnDelay<DevilSquareStartPlugIn>(gameConfiguration, DevilSquareRespawnDelay);
        SetMonsterRespawnDelay<BloodCastleStartPlugIn>(gameConfiguration, BloodCastleRespawnDelay);
    }

    /// <summary>
    /// Adapts the Chaos Castle definitions: six free tiers by level (see <see cref="ChaosCastleTierLevels"/>) without the
    /// Jewel of Creation as reward. Unlike the other events, all players of a tier still share one map, without parties.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void ApplyToChaosCastle(GameConfiguration gameConfiguration)
    {
        foreach (var definition in gameConfiguration.MiniGameDefinitions.Where(d => d.Type == MiniGameType.ChaosCastle))
        {
            if (definition.GameLevel < 1 || definition.GameLevel > ChaosCastleTierLevels.Count)
            {
                definition.IsActive = false;
                continue;
            }

            var (minimumLevel, maximumLevel) = ChaosCastleTierLevels[definition.GameLevel - 1];
            definition.IsActive = true;
            definition.TicketItem = null;
            definition.FreeTicketItem = null;
            definition.EntranceFee = 0;
            definition.RequiresMasterClass = false;
            definition.MinimumCharacterLevel = minimumLevel;
            definition.MaximumCharacterLevel = maximumLevel;
            definition.MinimumSpecialCharacterLevel = minimumLevel;
            definition.MaximumSpecialCharacterLevel = maximumLevel;
            definition.EnterDuration = EntranceDuration;

            foreach (var rewardGroup in definition.Rewards.Select(r => r.ItemReward).OfType<DropItemGroup>())
            {
                foreach (var item in rewardGroup.PossibleItems.Where(i => ClassicRates.ItemsNotInJewelDrop.Contains((i.Group, i.Number))).ToList())
                {
                    rewardGroup.PossibleItems.Remove(item);
                }
            }
        }
    }

    /// <summary>
    /// Removes the ancient items from the rewards of all Chaos Castles, because there are no ancient sets in the classic content.
    /// It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <returns>The task.</returns>
    public static async ValueTask RemoveChaosCastleAncientRewardsAsync(IContext context, GameConfiguration gameConfiguration)
    {
        foreach (var definition in gameConfiguration.MiniGameDefinitions.Where(d => d.Type == MiniGameType.ChaosCastle))
        {
            foreach (var reward in definition.Rewards.Where(r => r.ItemReward?.ItemType == SpecialItemType.Ancient).ToList())
            {
                var dropGroup = reward.ItemReward!;
                definition.Rewards.Remove(reward);
                await context.DeleteAsync(reward).ConfigureAwait(false);
                gameConfiguration.DropItemGroups.Remove(dropGroup);
                await context.DeleteAsync(dropGroup).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Adds the attributes of the daily entries (see <see cref="MiniGameEntryStats"/>) to every character class,
    /// so they're persisted with the characters. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void AddEntryDayAttributes(IContext context, GameConfiguration gameConfiguration)
    {
        foreach (var attribute in MiniGameEntryStats.All)
        {
            var persistent = gameConfiguration.Attributes.FirstOrDefault(a => a.Id == attribute.Id);
            if (persistent is null)
            {
                persistent = context.CreateNew<AttributeDefinition>(attribute.Id, attribute.Designation, attribute.Description);
                gameConfiguration.Attributes.Add(persistent);
            }

            foreach (var characterClass in gameConfiguration.CharacterClasses.Where(c => c.StatAttributes.All(a => a.Attribute != persistent)))
            {
                characterClass.StatAttributes.Add(context.CreateNew<StatAttributeDefinition>(persistent, 0, false));
            }
        }
    }

    /// <summary>
    /// Removes the drop groups of the <see cref="TicketPartsWithoutDrop"/> from the maps and monsters. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <returns>The task.</returns>
    public static async ValueTask RemoveTicketPartDropsAsync(IContext context, GameConfiguration gameConfiguration)
    {
        var dropGroups = gameConfiguration.DropItemGroups
            .Where(g => g.PossibleItems.Count > 0 && g.PossibleItems.All(i => TicketPartsWithoutDrop.Contains((i.Group, i.Number))))
            .ToList();
        foreach (var dropGroup in dropGroups)
        {
            foreach (var map in gameConfiguration.Maps)
            {
                map.DropItemGroups.Remove(dropGroup);
            }

            foreach (var monster in gameConfiguration.Monsters)
            {
                monster.DropItemGroups.Remove(dropGroup);
            }

            gameConfiguration.DropItemGroups.Remove(dropGroup);
            await context.DeleteAsync(dropGroup).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Configures the timetables of the event plugins.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ApplyToPlugIns(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler)
    {
        ApplyToEventStartPlugIns(gameConfiguration, referenceHandler);
        ApplyToChaosCastleStartPlugIn(gameConfiguration, referenceHandler);

        if (Find<MiniGameMedalsPlugIn>(gameConfiguration) is { } medals)
        {
            medals.IsActive = true;
            medals.SetConfiguration(new MiniGameMedalsConfiguration(), referenceHandler);
        }

        if (Find<TeamVsTeamPlugIn>(gameConfiguration) is { } teamVsTeam)
        {
            var configuration = TeamVsTeamConfiguration.Default;
            configuration.Timetable = TeamVsTeamTimes.ToList();
            teamVsTeam.IsActive = true;
            teamVsTeam.SetConfiguration(configuration, referenceHandler);
        }

        if (Find<GoldenInvasionPlugIn>(gameConfiguration) is { } golden)
        {
            var configuration = (PeriodicInvasionConfiguration)new GoldenInvasionPlugIn().CreateDefaultConfig();
            configuration.Timetable = [GoldenInvasionTime];
            ClassicGoldenInvasion.ApplyToInvasion(configuration);
            ClassicGoldenInvasion.ApplyAnnouncements(configuration);
            golden.IsActive = true;
            golden.SetConfiguration(configuration, referenceHandler);
        }
    }

    /// <summary>
    /// Configures the start plugins of the Devil Square and the Blood Castle: three slots a day, announced 5 and 2 minutes before.
    /// It replaces the former configuration, e.g. the single start of the former nightly event.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ApplyToEventStartPlugIns(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler)
    {
        if (Find<DevilSquareStartPlugIn>(gameConfiguration) is { } devilSquare)
        {
            var configuration = DevilSquareStartConfiguration.Default;
            Configure(configuration, DevilSquareTimes, "Devil Square", GameLogic.MiniGames.JoinMiniGameChatCommandPlugInBase.GetCommand(MiniGameType.DevilSquare));
            configuration.MonsterRespawnDelay = DevilSquareRespawnDelay;
            foreach (var scaling in configuration.PartySizeScalings)
            {
                scaling.MonsterCountFactor = Math.Min(scaling.MonsterCountFactor, DevilSquareMaximumMonsterFactor);
            }

            devilSquare.IsActive = true;
            devilSquare.SetConfiguration(configuration, referenceHandler);
        }

        if (Find<BloodCastleStartPlugIn>(gameConfiguration) is { } bloodCastle)
        {
            var configuration = BloodCastleStartConfiguration.Default;
            Configure(configuration, BloodCastleTimes, "Blood Castle", GameLogic.MiniGames.JoinMiniGameChatCommandPlugInBase.GetCommand(MiniGameType.BloodCastle));
            configuration.MonsterRespawnDelay = BloodCastleRespawnDelay;
            bloodCastle.IsActive = true;
            bloodCastle.SetConfiguration(configuration, referenceHandler);
        }
    }

    /// <summary>
    /// Configures and activates the start plugin of the Chaos Castle: three starts a day, announced 5 and 2 minutes before, entered by its chat command.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ApplyToChaosCastleStartPlugIn(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler)
    {
        if (Find<ChaosCastleStartPlugIn>(gameConfiguration) is not { } chaosCastle)
        {
            return;
        }

        var command = GameLogic.MiniGames.JoinMiniGameChatCommandPlugInBase.GetCommand(MiniGameType.ChaosCastle);
        var configuration = ChaosCastleStartConfiguration.Default;
        configuration.Timetable = ChaosCastleTimes.ToList();
        configuration.TaskDuration = SlotDuration;
        configuration.PreStartMessageDelay = TimeSpan.Zero;
        configuration.AnnouncementLeadTimes = AnnouncementLeadTimes.ToList();
        configuration.UpcomingMessage = $"Chaos Castle opens in {{0}} minute(s)! Join with {command}.";
        configuration.EntranceOpenedMessage = $"Chaos Castle is open for {{0}} minute(s)! Join with {command}.";
        configuration.EntranceClosedMessage = "Chaos Castle entrance closed.";
        chaosCastle.IsActive = true;
        chaosCastle.SetConfiguration(configuration, referenceHandler);
    }

    /// <summary>
    /// Removes the hint about the former limit of entries from the announcements of an existing configuration. Everything else of it stays as it is.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void RemoveEntryLimitFromAnnouncements(GameConfiguration gameConfiguration)
    {
        PlugInConfiguration?[] startPlugIns =
        [
            Find<DevilSquareStartPlugIn>(gameConfiguration),
            Find<BloodCastleStartPlugIn>(gameConfiguration),
            Find<ChaosCastleStartPlugIn>(gameConfiguration),
        ];
        foreach (var plugIn in startPlugIns)
        {
            foreach (var formerText in FormerEntryLimitTexts)
            {
                if (plugIn?.CustomConfiguration?.Contains(formerText, StringComparison.Ordinal) is true)
                {
                    plugIn.CustomConfiguration = plugIn.CustomConfiguration.Replace(formerText, string.Empty, StringComparison.Ordinal);
                }
            }
        }
    }

    /// <summary>
    /// Sets the start times of the Devil Square, the Blood Castle, the Chaos Castle and the Team vs Team in an existing configuration.
    /// Everything else of it stays as it is.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <remarks>
    /// The times are replaced in the JSON text, because the messages of the configuration are localized strings,
    /// which are only read with the converter which the server registers. Without it, they would get lost here.
    /// </remarks>
    public static void ApplyTimetables(GameConfiguration gameConfiguration)
    {
        SetTimetable<DevilSquareStartPlugIn>(gameConfiguration, DevilSquareTimes);
        SetTimetable<BloodCastleStartPlugIn>(gameConfiguration, BloodCastleTimes);
        SetTimetable<ChaosCastleStartPlugIn>(gameConfiguration, ChaosCastleTimes);
        SetTimetable<TeamVsTeamPlugIn>(gameConfiguration, TeamVsTeamTimes);
    }

    private static void SetMonsterRespawnDelay<TPlugIn>(GameConfiguration gameConfiguration, TimeSpan delay)
    {
        if (Find<TPlugIn>(gameConfiguration) is not { CustomConfiguration: { Length: > 0 } json } plugIn
            || JsonNode.Parse(json) is not JsonObject configuration)
        {
            return;
        }

        configuration[nameof(InstancedMiniGameStartConfiguration.MonsterRespawnDelay)] = delay.ToString("c", CultureInfo.InvariantCulture);
        plugIn.CustomConfiguration = configuration.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static void SetTimetable<TPlugIn>(GameConfiguration gameConfiguration, IReadOnlyList<TimeOnly> times)
    {
        if (Find<TPlugIn>(gameConfiguration) is not { CustomConfiguration: { Length: > 0 } json } plugIn
            || JsonNode.Parse(json) is not JsonObject configuration)
        {
            return;
        }

        var values = new JsonArray(times.Select(t => (JsonNode?)JsonValue.Create(t.ToString("HH:mm:ss", CultureInfo.InvariantCulture))).ToArray());
        if (configuration[nameof(PeriodicTaskConfiguration.Timetable)] is JsonObject list)
        {
            // With reference handling, a list is an object with an id and its values.
            list["$values"] = values;
        }
        else
        {
            configuration[nameof(PeriodicTaskConfiguration.Timetable)] = values;
        }

        plugIn.CustomConfiguration = configuration.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static IReadOnlyList<TimeOnly> EveryThirdHour(int firstHour)
        => PeriodicTaskConfiguration.GenerateTimeSequence(TimeSpan.FromHours(3), new TimeOnly(firstHour, 0)).ToList();

    private static void Configure(InstancedMiniGameStartConfiguration configuration, IEnumerable<TimeOnly> times, string name, string command)
    {
        configuration.Timetable = times.ToList();
        configuration.TaskDuration = SlotDuration;
        configuration.PreStartMessageDelay = TimeSpan.Zero;
        configuration.EntranceDuration = EntranceDuration;
        configuration.GameDuration = GameDuration;
        configuration.AnnouncementLeadTimes = AnnouncementLeadTimes.ToList();
        configuration.UpcomingMessage = $"{name} opens in {{0}} minute(s)! Join with {command}.";
        configuration.EntranceOpenedMessage = $"{name} is open for {{0}} minute(s)! Join with {command}.";
        configuration.EntranceClosedMessage = $"{name} entrance closed.";
        configuration.IsSharedPerTier = true;
        configuration.IsLevelSyncEnabled = true;
        configuration.PartySizeScalings = InstancedMiniGameStartConfiguration.CreateDefaultPartySizeScalings();
    }

    private static void Adapt(GameConfiguration gameConfiguration, MiniGameType type, IReadOnlyList<(int Minimum, int Maximum)> tierLevels)
    {
        foreach (var definition in gameConfiguration.MiniGameDefinitions.Where(d => d.Type == type))
        {
            if (definition.GameLevel < 1 || definition.GameLevel > tierLevels.Count)
            {
                definition.IsActive = false;
                continue;
            }

            var (minimumLevel, maximumLevel) = tierLevels[definition.GameLevel - 1];
            definition.IsActive = true;
            definition.TicketItem = null;
            definition.FreeTicketItem = null;
            definition.EntranceFee = 0;
            definition.RequiresMasterClass = false;
            definition.MinimumCharacterLevel = minimumLevel;
            definition.MaximumCharacterLevel = maximumLevel;
            definition.MinimumSpecialCharacterLevel = minimumLevel;
            definition.MaximumSpecialCharacterLevel = maximumLevel;
            definition.MinimumPlayerCount = 1;
            definition.MaximumPlayerCount = MaximumPlayersPerRoom;
            definition.MapCreationPolicy = MiniGameMapCreationPolicy.OnePerParty;
            definition.EnterDuration = EntranceDuration;
            definition.GameDuration = GameDuration;
            definition.AllowParty = true;
            if (definition.Entrance?.Map is { } map)
            {
                map.ExpMultiplier = 2;
            }
        }
    }

    private static PlugInConfiguration? Find<TPlugIn>(GameConfiguration gameConfiguration)
        => gameConfiguration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == typeof(TPlugIn).GUID);
}
