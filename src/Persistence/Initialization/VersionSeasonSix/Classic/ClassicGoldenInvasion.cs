// <copyright file="ClassicGoldenInvasion.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using System.Text.Json.Serialization;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The Golden Invasion of the classic server. The two golden monsters which drop the Box of Kundun +4, the Golden Lizard King in Atlans
/// and the Golden Tantallos in Tarkan, are as strong as the Death Beam Knight, so that they aren't killed as easily as normal monsters.
/// The damage of the players to them follows the rules of the bosses, see <see cref="BossResetDamagePlugIn"/>.
/// In return for their strength, fewer of them appear and the invasion takes longer. Each kill announces how many of them are left.
/// </summary>
/// <remarks>
/// They keep their level, their ranges and speed, their skill and their drop. The other golden monsters aren't changed.
/// </remarks>
public static class ClassicGoldenInvasion
{
    /// <summary>
    /// The number of the boss which gives its strength to the golden monsters, the Death Beam Knight.
    /// </summary>
    public const short StrengthBossNumber = 63;

    /// <summary>
    /// The number of each of the <see cref="Monsters"/> which appear in one invasion.
    /// </summary>
    public const ushort Count = 4;

    /// <summary>
    /// Gets the duration of the invasion. The golden monsters which are still alive disappear at its end.
    /// </summary>
    public static readonly TimeSpan Duration = TimeSpan.FromHours(2);

    /// <summary>
    /// Gets the interval in which the players are reminded of the running invasion.
    /// </summary>
    public static readonly TimeSpan ReminderInterval = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Gets the time before the invasion at which it's announced.
    /// </summary>
    public static readonly TimeSpan AnnouncementLeadTime = TimeSpan.FromMinutes(5);

    // The client shows a text of this length in two lines and splits it at the last space of the first half.
    // The texts are written so that this is the space between the two sentences.
    private const string UpcomingMessage = "The golden invasion starts in {0} minute(s)! The strongest appear in Atlans and Tarkan.";

    private const string StartMessage = "The golden invasion is on until {endTime}! Dragons: {mapName}. Strongest: Atlans, Tarkan.";

    private const string ReminderMessage = "Golden invasion until {endTime}! Strongest ones left: {remaining}.";

    private static readonly IReadOnlyList<AttributeDefinition> Resistances = [Stats.PoisonResistance, Stats.IceResistance, Stats.WaterResistance, Stats.FireResistance];

    /// <summary>
    /// Gets the golden monsters which drop the Box of Kundun +4, with the map on which they appear.
    /// </summary>
    public static IReadOnlyList<(short MonsterNumber, short MapNumber)> Monsters { get; } =
    [
        (80, 7), // Golden Lizard King, Atlans
        (82, 8), // Golden Tantallos, Tarkan
    ];

    /// <summary>
    /// Gives the strength of the Death Beam Knight to the <see cref="Monsters"/>.
    /// It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void ApplyStrength(IContext context, GameConfiguration gameConfiguration)
    {
        var strength = ClassicBosses.Bosses.Single(boss => boss.MonsterNumber == StrengthBossNumber).Strength;
        var strengthBoss = gameConfiguration.Monsters.FirstOrDefault(m => m.Number == StrengthBossNumber);
        foreach (var (monsterNumber, _) in Monsters)
        {
            if (gameConfiguration.Monsters.FirstOrDefault(m => m.Number == monsterNumber) is not { } monster)
            {
                continue;
            }

            ClassicBosses.ApplyStrength(context, gameConfiguration, monster, strength);
            foreach (var resistance in Resistances)
            {
                if (strengthBoss?.Attributes.FirstOrDefault(a => a.AttributeDefinition?.Id == resistance.Id) is { } source
                    && monster.Attributes.FirstOrDefault(a => a.AttributeDefinition?.Id == resistance.Id) is { } target)
                {
                    target.Value = source.Value;
                }
            }
        }
    }

    /// <summary>
    /// Adds the <see cref="Monsters"/> to the bosses of the damage rules, if they are missing.
    /// </summary>
    /// <param name="configuration">The configuration of the <see cref="BossResetDamagePlugIn"/>.</param>
    public static void AddToBosses(BossResetDamageConfiguration configuration)
    {
        foreach (var (monsterNumber, mapNumber) in Monsters)
        {
            if (!configuration.Bosses.Any(b => b.MonsterNumber == monsterNumber && b.MapNumber == mapNumber))
            {
                configuration.Bosses.Add(new BossResetDamageBoss { MonsterNumber = monsterNumber, MapNumber = mapNumber });
            }
        }
    }

    /// <summary>
    /// Sets the duration of the invasion, the <see cref="Count"/> of the <see cref="Monsters"/> and the announcement of the remaining ones.
    /// The timetable, the messages and the other golden monsters stay as they are.
    /// </summary>
    /// <param name="configuration">The configuration of the <see cref="GoldenInvasionPlugIn"/>.</param>
    public static void ApplyToInvasion(PeriodicInvasionConfiguration configuration)
    {
        configuration.TaskDuration = Duration;
        foreach (var spawn in configuration.Mobs.Where(spawn => Monsters.Any(m => m.MonsterNumber == spawn.MonsterId)))
        {
            spawn.Count = Count;
            spawn.AnnounceRemaining = true;
        }
    }

    /// <summary>
    /// Announces the invasion 5 minutes before its start, names all maps of the strong monsters and the end at the start, and reminds of it every 30 minutes.
    /// A start message which the server owner changed is kept.
    /// </summary>
    /// <param name="configuration">The configuration of the <see cref="GoldenInvasionPlugIn"/>.</param>
    public static void ApplyAnnouncements(PeriodicInvasionConfiguration configuration)
    {
        var defaults = (PeriodicInvasionConfiguration)new GoldenInvasionPlugIn().CreateDefaultConfig();
        if (configuration.StartMessage == defaults.StartMessage)
        {
            configuration.StartMessage = StartMessage;
        }

        configuration.AnnouncementLeadTimes = [AnnouncementLeadTime];
        configuration.UpcomingMessage = UpcomingMessage;
        configuration.ReminderInterval = ReminderInterval;
        configuration.ReminderMessage = ReminderMessage;
    }

    /// <summary>
    /// Applies the <see cref="ApplyAnnouncements"/> to the plugin configuration of an existing database. All other settings stay as they are.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ApplyAnnouncementsToPlugIn(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler)
    {
        if (gameConfiguration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == typeof(GoldenInvasionPlugIn).GUID) is { } invasion
            && invasion.GetConfiguration<PeriodicInvasionConfiguration>(referenceHandler) is { } configuration)
        {
            ApplyAnnouncements(configuration);
            invasion.SetConfiguration(configuration, referenceHandler);
        }
    }

    /// <summary>
    /// Applies the changes to the plugin configurations of an existing database. The other settings stay as the server owner set them,
    /// e.g. the limit of one hit to a boss and the time of the invasion. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ApplyToPlugIns(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler)
    {
        if (gameConfiguration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == typeof(BossResetDamagePlugIn).GUID) is { } bossRules
            && bossRules.GetConfiguration<BossResetDamageConfiguration>(referenceHandler) is { } bossConfiguration)
        {
            AddToBosses(bossConfiguration);
            bossRules.SetConfiguration(bossConfiguration, referenceHandler);
        }

        if (gameConfiguration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == typeof(GoldenInvasionPlugIn).GUID) is { } invasion
            && invasion.GetConfiguration<PeriodicInvasionConfiguration>(referenceHandler) is { } invasionConfiguration)
        {
            ApplyToInvasion(invasionConfiguration);
            invasion.SetConfiguration(invasionConfiguration, referenceHandler);
        }
    }
}
