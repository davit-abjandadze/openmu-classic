// <copyright file="ClassicEvents.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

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
/// The events of the classic server: free Devil Square and Blood Castle three times a day, in which all solo players
/// and parties of a tier share its room, entered by /joinds and /joinbc, four times per day, event and IP address;
/// the free Chaos Castle three times a day, entered by /joincc, four times per day and IP address;
/// the Golden Invasion and the Team vs Team in the night.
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
    /// The duration of a whole slot: entrance, countdown, game and exit, with some reserve.
    /// </summary>
    public static readonly TimeSpan SlotDuration = TimeSpan.FromMinutes(25);

    /// <summary>
    /// The times before a start at which it's announced.
    /// </summary>
    public static readonly IReadOnlyList<TimeSpan> AnnouncementLeadTimes = [TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(2)];

    /// <summary>
    /// The hint about the limit of entries in the announcements of the Devil Square, the Blood Castle and the Chaos Castle.
    /// </summary>
    public static readonly string EntryLimitText = $"({ClassicPlugInDefaults.EventEntriesPerIpAndDay} per day per IP)";

    /// <summary>
    /// The former hint of the announcements, when every account could enter each of these events once per day.
    /// </summary>
    private const string FormerEntryLimitText = "(once per day)";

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
    /// The start times of the Chaos Castle, in the time zone of the server. They don't overlap with the other events.
    /// </summary>
    public static readonly IReadOnlyList<TimeOnly> ChaosCastleTimes = [new(14, 0), new(17, 0), new(21, 0)];

    /// <summary>
    /// The start times of the Devil Square, in the time zone of the server.
    /// </summary>
    public static readonly IReadOnlyList<TimeOnly> DevilSquareTimes = [new(13, 0), new(19, 0), new(22, 0)];

    /// <summary>
    /// The start times of the Blood Castle, in the time zone of the server.
    /// </summary>
    public static readonly IReadOnlyList<TimeOnly> BloodCastleTimes = [new(13, 30), new(19, 30), new(22, 30)];

    /// <summary>
    /// The start time of the Golden Invasion, in the time zone of the server.
    /// </summary>
    public static readonly TimeOnly GoldenInvasionTime = new(23, 0);

    /// <summary>
    /// The start time of the registration of the Team vs Team, in the time zone of the server.
    /// </summary>
    public static readonly TimeOnly TeamVsTeamTime = new(23, 30);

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
            configuration.Timetable = [TeamVsTeamTime];
            teamVsTeam.IsActive = true;
            teamVsTeam.SetConfiguration(configuration, referenceHandler);
        }

        if (Find<GoldenInvasionPlugIn>(gameConfiguration) is { } golden)
        {
            var configuration = (PeriodicInvasionConfiguration)new GoldenInvasionPlugIn().CreateDefaultConfig();
            configuration.Timetable = [GoldenInvasionTime];
            ClassicGoldenInvasion.ApplyToInvasion(configuration);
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
            devilSquare.IsActive = true;
            devilSquare.SetConfiguration(configuration, referenceHandler);
        }

        if (Find<BloodCastleStartPlugIn>(gameConfiguration) is { } bloodCastle)
        {
            var configuration = BloodCastleStartConfiguration.Default;
            Configure(configuration, BloodCastleTimes, "Blood Castle", GameLogic.MiniGames.JoinMiniGameChatCommandPlugInBase.GetCommand(MiniGameType.BloodCastle));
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
        configuration.UpcomingMessage = $"Chaos Castle opens in {{0}} minute(s)! Join with {command} {EntryLimitText}.";
        configuration.EntranceOpenedMessage = $"Chaos Castle is open for {{0}} minute(s)! Join with {command} {EntryLimitText}.";
        configuration.EntranceClosedMessage = "Chaos Castle entrance closed.";
        chaosCastle.IsActive = true;
        chaosCastle.SetConfiguration(configuration, referenceHandler);
    }

    /// <summary>
    /// Replaces the hint about the limit of entries in the announcements of an existing configuration. Everything else of it stays as it is.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void ApplyEntryLimitToAnnouncements(GameConfiguration gameConfiguration)
    {
        PlugInConfiguration?[] startPlugIns =
        [
            Find<DevilSquareStartPlugIn>(gameConfiguration),
            Find<BloodCastleStartPlugIn>(gameConfiguration),
            Find<ChaosCastleStartPlugIn>(gameConfiguration),
        ];
        foreach (var plugIn in startPlugIns)
        {
            if (plugIn?.CustomConfiguration?.Contains(FormerEntryLimitText, StringComparison.Ordinal) is true)
            {
                plugIn.CustomConfiguration = plugIn.CustomConfiguration.Replace(FormerEntryLimitText, EntryLimitText, StringComparison.Ordinal);
            }
        }
    }

    private static void Configure(InstancedMiniGameStartConfiguration configuration, IEnumerable<TimeOnly> times, string name, string command)
    {
        configuration.Timetable = times.ToList();
        configuration.TaskDuration = SlotDuration;
        configuration.PreStartMessageDelay = TimeSpan.Zero;
        configuration.EntranceDuration = EntranceDuration;
        configuration.GameDuration = GameDuration;
        configuration.AnnouncementLeadTimes = AnnouncementLeadTimes.ToList();
        configuration.UpcomingMessage = $"{name} opens in {{0}} minute(s)! Join with {command} {EntryLimitText}.";
        configuration.EntranceOpenedMessage = $"{name} is open for {{0}} minute(s)! Join with {command} {EntryLimitText}.";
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
