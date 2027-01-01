// <copyright file="ClassicPlugInDefaults.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.CashShop;
using MUnique.OpenMU.GameLogic.CastleSiege;
using MUnique.OpenMU.GameLogic.Crywolf;
using MUnique.OpenMU.GameLogic.FarmReturn;
using MUnique.OpenMU.GameLogic.HuntingRewards;
using MUnique.OpenMU.GameLogic.ItemExchange;
using MUnique.OpenMU.GameLogic.Legend;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.MiniGames.Medals;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.PlugIns.InvasionEvents;
using MUnique.OpenMU.GameLogic.PlugIns.ItemRegistration;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;
using MUnique.OpenMU.GameLogic.PlugIns.UnlockCharacterClass;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.GameLogic.Raklion;
using MUnique.OpenMU.GameLogic.Resets;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Activates and configures the plugins of the classic server:
/// resets with a rising required level, the experience rate by resets,
/// and the PvP spots with prestige. The cash shop, the hunting rewards (/jewels, /hunt),
/// the White Wizard and Red Dragon invasions, the Happy Hour and the Crywolf event are deactivated.
/// </summary>
public static class ClassicPlugInDefaults
{
    /// <summary>
    /// The maximum reset count which the server reset limit reaches.
    /// </summary>
    public const int MaximumResets = 55;

    /// <summary>
    /// The Zen which clearing the killer status with /pkclear costs.
    /// </summary>
    public const int PkClearZenCost = 2_000_000_000;

    /// <summary>
    /// The character level which /resetstats requires.
    /// </summary>
    public const int StatResetRequiredLevel = 50;

    /// <summary>
    /// The Zen which taking the stat points back with /resetstats costs.
    /// </summary>
    public const int StatResetZenCost = 1_000_000_000;

    /// <summary>
    /// The points per reset, which are multiplied with the reset count: the first reset gives 500 points, the second 1000, and so on.
    /// </summary>
    public const int ClassicPointsPerReset = 500;

    /// <summary>
    /// The lowest drop level of the excellent items which the monsters of Tarkan, Icarus and Aida drop:
    /// nothing below the Legendary, Dragon and Guardian sets, e.g. the Legendary Helm and the Guardian Gloves (both 50).
    /// The Legendary Gloves, Boots and Shield and the Legendary Sword (44 to 48) are below it, together with the Plate and Spirit sets.
    /// </summary>
    public const int HighMapsMinimumExcellentDropLevel = 50;

    /// <summary>
    /// The highest drop level of the excellent items which the monsters of Tarkan, Icarus and Aida drop:
    /// just below the Grand Soul and Storm Crow Gloves and the Staff of Resurrection (70), so nothing of the
    /// Grand Soul, Dark Phoenix, Black Dragon, Divine and Storm Crow sets and no weapons of their level drops there.
    /// </summary>
    public const int HighMapsMaximumExcellentDropLevel = 69;

    /// <summary>
    /// The maximum number of accounts which are logged in at the same time from one IP address,
    /// including the accounts which play in the offline mode (<c>/offlevel</c>).
    /// </summary>
    public const int MaximumAccountsPerIp = 2;

    /// <summary>
    /// The maximum number of accounts of one IP address which take part in the same event, e.g. the Devil Square.
    /// </summary>
    /// <remarks>It applies to the Team vs Team. The Devil Square, the Blood Castle and the Chaos Castle can be entered without a limit, see <see cref="EventEntriesPerIpAndDay"/>.</remarks>
    public const int MaximumAccountsPerIpInEvents = 1;

    /// <summary>
    /// The number of entries per day which one IP address has into each of the Devil Square, the Blood Castle and the
    /// Chaos Castle, no matter with which of its accounts: as many as it wants, because one of these events starts every hour.
    /// </summary>
    public const int EventEntriesPerIpAndDay = EventAccountsPerIpConfiguration.UnlimitedEntries;

    /// <summary>
    /// The multiplier of the experience of the VIP accounts on every game server: 150x instead of 100x.
    /// </summary>
    public const float VipExperienceMultiplier = 1.5f;

    /// <summary>
    /// The id of the game server which hosts the Castle Siege, the first server (Goddard).
    /// The other servers (e.g. the VIP server) share the castle data, so they must not run their own siege.
    /// </summary>
    public const byte CastleSiegeGameServerId = 0;

    /// <summary>
    /// The number of the merchant whose store the command <c>/npc</c> opens: the Potion Girl Amy, who has potions, arrows and
    /// bolts. Like in every store, all items can be sold there, too.
    /// </summary>
    private const short NpcCommandMerchantNumber = 253;

    /// <summary>
    /// The plugins which the classic server doesn't use: the White Wizard and Red Dragon invasions, the Happy Hour,
    /// the Raklion event, whose maps are removed, and the Crywolf event (see <see cref="DeactivateCrywolf"/>).
    /// </summary>
    private static readonly Type[] InactivePlugIns =
    [
        typeof(WhiteWizardInvasionPlugIn),
        typeof(RedDragonInvasionPlugIn),
        typeof(HappyHourPlugIn),
        typeof(RaklionPlugIn),
        typeof(CrywolfPlugIn),
    ];

    /// <summary>
    /// The plugins which are disabled by default, but used by the classic server:
    /// the stat commands of the players (e.g. <c>/str 100</c>), <c>/openware</c>, the game master commands for the level and the NPCs,
    /// and the solo experience in a party.
    /// </summary>
    private static readonly Type[] ActivePlugIns =
    [
        typeof(AddStrengthStatChatCommandPlugIn),
        typeof(AddAgilityStatChatCommandPlugIn),
        typeof(AddVitalityStatChatCommandPlugIn),
        typeof(AddEnergyStatChatCommandPlugIn),
        typeof(AddCommandStatChatCommandPlugIn),
        typeof(OpenWarehouseChatCommandPlugIn),
        typeof(GetLevelChatCommandPlugIn),
        typeof(SetLevelChatCommandPlugIn),
        typeof(NpcChatCommandPlugIn),
        typeof(PartySoloExperiencePlugIn),
    ];

    /// <summary>
    /// Applies the defaults to the plugin configurations of the game configuration.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void Apply(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler)
    {
        if (Find<ResetFeaturePlugIn>(gameConfiguration) is { } reset)
        {
            reset.IsActive = true;
            reset.SetConfiguration(CreateResetConfiguration(), referenceHandler);
        }

        if (Find<StatResetFeaturePlugIn>(gameConfiguration) is { } statReset)
        {
            ApplyStatResetRequirements(statReset, referenceHandler);
        }

        if (Find<PvpClassBalancePlugIn>(gameConfiguration) is { } pvpClassBalance)
        {
            ApplyPvpClassBalance(pvpClassBalance, referenceHandler);
        }

        if (Find<SpeedLimitPlugIn>(gameConfiguration) is { } speedLimit)
        {
            ApplySpeedLimit(speedLimit, referenceHandler);
        }

        if (Find<ResetExperienceRatePlugIn>(gameConfiguration) is { } experience)
        {
            experience.IsActive = true;
            experience.SetConfiguration(ResetExperienceRateConfiguration.CreateDefault(), referenceHandler);
        }

        if (Find<VipExperiencePlugIn>(gameConfiguration) is { } vipExperience)
        {
            ApplyVipExperience(vipExperience, referenceHandler);
        }

        // The hunting rewards are configured, but not offered; they can be activated in the admin panel.
        if (Find<HuntingJewelPlugIn>(gameConfiguration) is { } huntingJewels)
        {
            huntingJewels.IsActive = false;
            huntingJewels.SetConfiguration(new HuntingJewelConfiguration(), referenceHandler);
        }

        if (Find<HuntingPointsPlugIn>(gameConfiguration) is { } huntingPoints)
        {
            huntingPoints.IsActive = false;
            huntingPoints.SetConfiguration(HuntingPointsConfiguration.CreateDefault(), referenceHandler);
        }

        if (Find<ItemExchangeChatCommandPlugIn>(gameConfiguration) is { } itemExchange)
        {
            itemExchange.IsActive = true;
            itemExchange.SetConfiguration(new ItemExchangeConfiguration(), referenceHandler);
        }

        if (Find<OlympiadPlugIn>(gameConfiguration) is { } olympiad)
        {
            olympiad.IsActive = true;
            olympiad.SetConfiguration(new OlympiadConfiguration(), referenceHandler);
        }

        if (Find<LegendPlugIn>(gameConfiguration) is { } legend)
        {
            legend.IsActive = true;
            legend.SetConfiguration(new LegendConfiguration(), referenceHandler);
        }

        if (Find<PveBuffPlugIn>(gameConfiguration) is { } pveBuff)
        {
            pveBuff.IsActive = true;
            pveBuff.SetConfiguration(new PveBuffConfiguration(), referenceHandler);
        }

        if (Find<FarmReturnPlugIn>(gameConfiguration) is { } farmReturn)
        {
            farmReturn.IsActive = true;
            farmReturn.SetConfiguration(ClassicFarmReturn.CreateConfiguration(), referenceHandler);
        }

        if (Find<PvpSpotsPlugIn>(gameConfiguration) is { } pvp)
        {
            var configuration = new PvpSpotsConfiguration();
            foreach (var spot in ClassicPvpSpots.Create(gameConfiguration))
            {
                configuration.Spots.Add(spot);
            }

            pvp.IsActive = true;
            pvp.SetConfiguration(configuration, referenceHandler);
        }

        // A classic server has no cash shop: the client's shop (X key) is refused and no points are granted.
        if (Find<CashShopFeaturePlugIn>(gameConfiguration) is { } cashShop)
        {
            cashShop.IsActive = false;
        }

        // The inventory extensions are locked at the start; each Magic Backpack, which Thompson sells for silver medals, unlocks one.
        if (Find<StartingInventoryExtensionsPlugIn>(gameConfiguration) is { } inventoryExtensions)
        {
            inventoryExtensions.IsActive = false;
        }

        if (Find<ItemLevelLimitPlugIn>(gameConfiguration) is { } itemLevelLimit)
        {
            itemLevelLimit.IsActive = true;
            itemLevelLimit.SetConfiguration(new ItemLevelLimitConfiguration(), referenceHandler);
        }

        if (Find<BossAndBoxAnnouncementsPlugIn>(gameConfiguration) is { } announcements)
        {
            announcements.IsActive = true;
            announcements.SetConfiguration(new BossAndBoxAnnouncementsConfiguration(), referenceHandler);
        }

        if (Find<MedalMerchantPlugIn>(gameConfiguration) is { } medalMerchant)
        {
            medalMerchant.IsActive = true;
            medalMerchant.SetConfiguration(MedalMerchantConfiguration.CreateDefault(), referenceHandler);
        }

        if (Find<UnlockedCharacterClassesPlugIn>(gameConfiguration) is { } unlockedClasses)
        {
            unlockedClasses.IsActive = true;
            unlockedClasses.SetConfiguration(new UnlockedCharacterClassesConfiguration(), referenceHandler);
        }

        if (Find<MapExcellentDropLevelsPlugIn>(gameConfiguration) is { } excellentDropLevels)
        {
            excellentDropLevels.IsActive = true;
            excellentDropLevels.SetConfiguration(CreateExcellentDropLevelsConfiguration(), referenceHandler);
        }

        if (Find<MonsterDropLevelsPlugIn>(gameConfiguration) is { } monsterDropLevels)
        {
            monsterDropLevels.IsActive = true;
            monsterDropLevels.SetConfiguration(CreateMonsterDropLevelsConfiguration(gameConfiguration), referenceHandler);
        }

        if (Find<ExcellentOptionRatesPlugIn>(gameConfiguration) is { } excellentOptionRates)
        {
            excellentOptionRates.IsActive = true;
            excellentOptionRates.SetConfiguration(CreateExcellentOptionRatesConfiguration(), referenceHandler);
        }

        if (Find<MonsterDamageByClassPlugIn>(gameConfiguration) is { } monsterDamageByClass)
        {
            monsterDamageByClass.IsActive = true;
            monsterDamageByClass.SetConfiguration(ClassicClassBalance.CreateMonsterDamageConfiguration(), referenceHandler);
        }

        if (Find<BossResetDamagePlugIn>(gameConfiguration) is { } bossResetDamage)
        {
            bossResetDamage.IsActive = true;
            bossResetDamage.SetConfiguration(ClassicBosses.CreateResetDamageConfiguration(), referenceHandler);
        }

        if (Find<MaximumConnectionsPerIpPlugIn>(gameConfiguration) is { } maximumAccountsPerIp)
        {
            maximumAccountsPerIp.IsActive = true;
            maximumAccountsPerIp.SetConfiguration(CreateMaximumAccountsPerIpConfiguration(), referenceHandler);
        }

        if (Find<EventAccountsPerIpPlugIn>(gameConfiguration) is { } eventAccountsPerIp)
        {
            eventAccountsPerIp.IsActive = true;
            eventAccountsPerIp.SetConfiguration(CreateEventAccountsPerIpConfiguration(), referenceHandler);
        }

        Find<PkClearChatCommandPlugIn>(gameConfiguration)?.SetConfiguration(CreatePkClearConfiguration(), referenceHandler);

        SetActive(gameConfiguration, false, InactivePlugIns);
        SetActive(gameConfiguration, true, ActivePlugIns);
        SetMerchantOfNpcCommand(gameConfiguration, referenceHandler);
        ActivateCastleSiegePlugIns(gameConfiguration);
        Find<CastleSiegePlugIn>(gameConfiguration)?.SetConfiguration(CreateCastleSiegeConfiguration(), referenceHandler);
    }

    /// <summary>
    /// Creates the configuration of the <see cref="PkClearChatCommandPlugIn"/>: clearing the killer status costs
    /// <see cref="PkClearZenCost"/>, regardless of the number of kills.
    /// </summary>
    /// <returns>The configuration.</returns>
    public static PkClearChatCommandPlugIn.PKClearConfiguration CreatePkClearConfiguration() => new()
    {
        AllowRegularPlayers = true,
        ZenCostPerKill = PkClearZenCost,
        MaximumZenCost = PkClearZenCost,
    };

    /// <summary>
    /// Sets the cost of the <see cref="PkClearChatCommandPlugIn"/> to <see cref="PkClearZenCost"/>,
    /// and creates its configuration if it doesn't exist yet. Its activation is left as it is.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ApplyPkClearCost(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<PkClearChatCommandPlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(PkClearChatCommandPlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            plugInConfiguration.IsActive = true;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.SetConfiguration(CreatePkClearConfiguration(), referenceHandler);
    }

    /// <summary>
    /// Activates the <see cref="PvpClassBalancePlugIn"/> with the factors of the <see cref="ClassicPvpClassBalance"/>,
    /// and creates its configuration if it doesn't exist yet. Changed factors are replaced.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivatePvpClassBalance(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<PvpClassBalancePlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(PvpClassBalancePlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        ApplyPvpClassBalance(plugInConfiguration, referenceHandler);
    }

    /// <summary>
    /// Activates the <see cref="SpeedLimitPlugIn"/> with the limits of <see cref="ClassicSpeedLimit"/>, and creates its configuration if it doesn't exist yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivateSpeedLimit(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<SpeedLimitPlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(SpeedLimitPlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        ApplySpeedLimit(plugInConfiguration, referenceHandler);
    }

    /// <summary>
    /// Activates the <see cref="StatResetFeaturePlugIn"/> (/resetstats) with the <see cref="StatResetRequiredLevel"/> and the
    /// <see cref="StatResetZenCost"/>, and creates its configuration if it doesn't exist yet. The other settings are kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivateStatReset(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<StatResetFeaturePlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(StatResetFeaturePlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        ApplyStatResetRequirements(plugInConfiguration, referenceHandler);
    }

    /// <summary>
    /// Creates the configuration of the <see cref="CastleSiegePlugIn"/>: only the game server <see cref="CastleSiegeGameServerId"/> hosts the siege.
    /// </summary>
    /// <returns>The configuration of the <see cref="CastleSiegePlugIn"/>.</returns>
    public static CastleSiegePlugInConfiguration CreateCastleSiegeConfiguration()
        => new() { GameServerIds = new List<byte> { CastleSiegeGameServerId } };

    /// <summary>
    /// Lets only the game server <see cref="CastleSiegeGameServerId"/> host the Castle Siege,
    /// and creates the configuration of the <see cref="CastleSiegePlugIn"/> if it doesn't exist yet.
    /// Its activation is left as it is.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ConfigureCastleSiegeGameServer(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<CastleSiegePlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(CastleSiegePlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            plugInConfiguration.IsActive = true;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.SetConfiguration(CreateCastleSiegeConfiguration(), referenceHandler);
    }

    /// <summary>
    /// Gets the plugins of the Castle Siege: the plugins of the Castle Siege namespaces of the game logic and the game server
    /// (the siege itself, its NPCs, the packet handlers and the views of the registration, the marks, the status, the taxes,
    /// the owner logo, the defense and the siege weapons), and the consume handlers of the Life Stone and the siege potions.
    /// </summary>
    /// <returns>The plugin types.</returns>
    /// <remarks>
    /// They are found by their namespace instead of being listed, so that plugins which are added to the Castle Siege later are covered as well.
    /// </remarks>
    public static IEnumerable<Type> GetCastleSiegePlugInTypes()
        => new[] { typeof(GameLogic.CastleSiege.CastleSiegePlugIn).Assembly, typeof(GameServer.GameServer).Assembly }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false }
                           && type.GetCustomAttributes(typeof(PlugInAttribute), false).Length > 0
                           && !type.IsAssignableTo(typeof(GameLogic.IDisabledByDefault))
                           && ((type.Namespace?.EndsWith(".CastleSiege", StringComparison.Ordinal) ?? false)
                               || type.Name.Contains("Siege", StringComparison.Ordinal)));

    /// <summary>
    /// Activates all <see cref="GetCastleSiegePlugInTypes">plugins of the Castle Siege</see>.
    /// Without them, e.g. the guardsman doesn't open the registration and the client gets no status of the siege.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <remarks>
    /// The plugin configurations which don't exist yet are created active by the server at its start, so they don't have to be created here.
    /// </remarks>
    public static void ActivateCastleSiegePlugIns(GameConfiguration gameConfiguration)
    {
        SetActive(gameConfiguration, true, GetCastleSiegePlugInTypes());
    }

    /// <summary>
    /// Activates the <see cref="PartySoloExperiencePlugIn"/>, and creates its plugin configuration if it doesn't exist yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    public static void ActivatePartySoloExperience(GameConfiguration gameConfiguration, IContext context)
    {
        if (Find<PartySoloExperiencePlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(PartySoloExperiencePlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
    }

    /// <summary>
    /// Activates the <see cref="VipExperiencePlugIn"/> with <see cref="VipExperienceMultiplier"/>,
    /// and creates its plugin configuration if it doesn't exist yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivateVipExperience(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<VipExperiencePlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(VipExperiencePlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        ApplyVipExperience(plugInConfiguration, referenceHandler);
    }

    /// <summary>
    /// Creates the configuration of the <see cref="EventAccountsPerIpPlugIn"/> with <see cref="MaximumAccountsPerIpInEvents"/> accounts per IP address,
    /// and <see cref="EventEntriesPerIpAndDay"/> entries per IP address and day.
    /// </summary>
    /// <returns>The configuration of the <see cref="EventAccountsPerIpPlugIn"/>.</returns>
    public static EventAccountsPerIpConfiguration CreateEventAccountsPerIpConfiguration()
        => new() { MaximumAccountsPerIp = MaximumAccountsPerIpInEvents, MaximumEntriesPerIpAndDay = EventEntriesPerIpAndDay };

    /// <summary>
    /// Activates the <see cref="EventAccountsPerIpPlugIn"/> with <see cref="MaximumAccountsPerIpInEvents"/> accounts per IP address,
    /// and creates its plugin configuration if it doesn't exist yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivateEventAccountsPerIp(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<EventAccountsPerIpPlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(EventAccountsPerIpPlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(CreateEventAccountsPerIpConfiguration(), referenceHandler);
    }

    /// <summary>
    /// Creates the configuration of the <see cref="MaximumConnectionsPerIpPlugIn"/> with <see cref="MaximumAccountsPerIp"/> accounts per IP address.
    /// </summary>
    /// <returns>The configuration of the <see cref="MaximumConnectionsPerIpPlugIn"/>.</returns>
    public static MaximumConnectionsPerIpPlugInConfiguration CreateMaximumAccountsPerIpConfiguration()
        => new() { MaximumConnectionsPerIp = MaximumAccountsPerIp };

    /// <summary>
    /// Activates the <see cref="MaximumConnectionsPerIpPlugIn"/> with <see cref="MaximumAccountsPerIp"/> accounts per IP address,
    /// and creates its plugin configuration if it doesn't exist yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivateMaximumAccountsPerIp(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<MaximumConnectionsPerIpPlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(MaximumConnectionsPerIpPlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(CreateMaximumAccountsPerIpConfiguration(), referenceHandler);
    }

    /// <summary>
    /// Creates the excellent item drop levels of the classic server: in Tarkan, Icarus and Aida, the monsters drop
    /// excellent items between <see cref="HighMapsMinimumExcellentDropLevel"/> and <see cref="HighMapsMaximumExcellentDropLevel"/>.
    /// Normal items still drop by the monster level.
    /// </summary>
    /// <returns>The configuration of the <see cref="MapExcellentDropLevelsPlugIn"/>.</returns>
    public static MapExcellentDropLevelsConfiguration CreateExcellentDropLevelsConfiguration()
    {
        var configuration = new MapExcellentDropLevelsConfiguration();
        foreach (var mapNumber in new[] { Version095d.Maps.Tarkan.Number, Version095d.Maps.Icarus.Number, ClassicAida.MapNumber })
        {
            configuration.Maps.Add(new()
            {
                MapNumber = mapNumber,
                MinimumDropLevel = HighMapsMinimumExcellentDropLevel,
                MaximumDropLevel = HighMapsMaximumExcellentDropLevel,
            });
        }

        return configuration;
    }

    /// <summary>
    /// Lets the Golden Archer give a jewel for every <see cref="ItemRegistrationConfiguration.RenasPerJewel"/> registered Renas.
    /// The zen for each Rena and the rules of other NPCs stay as they are.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <remarks>
    /// The values are replaced in the JSON text, so that a reference to a drop item group, which may be set in the admin panel, is kept.
    /// </remarks>
    public static void ApplyRenaJewels(GameConfiguration gameConfiguration)
    {
        if (Find<ItemRegistrationFeaturePlugIn>(gameConfiguration) is not { CustomConfiguration: { Length: > 0 } json } plugInConfiguration
            || JsonNode.Parse(json) is not JsonObject configuration)
        {
            return;
        }

        // With reference handling, a list is an object with an id and its values.
        var ruleList = configuration[nameof(ItemRegistrationConfiguration.Rules)];
        var rules = (ruleList is JsonObject list ? list["$values"] : ruleList) as JsonArray;
        var archerRule = rules?.OfType<JsonObject>()
            .FirstOrDefault(r => r[nameof(NpcItemRegistrationRule.NpcNumber)]?.GetValue<short>() == ItemRegistrationConfiguration.GoldenArcherNumber);
        if (archerRule is null)
        {
            return;
        }

        archerRule[nameof(NpcItemRegistrationRule.AcceptedItemLevel)] = 0;
        archerRule[nameof(NpcItemRegistrationRule.ItemsPerBonus)] = ItemRegistrationConfiguration.RenasPerJewel;
        archerRule[nameof(NpcItemRegistrationRule.BonusItems)] = new JsonArray(ItemRegistrationConfiguration.RenaJewels.Select(jewel => (JsonNode?)JsonValue.Create(jewel)).ToArray());
        plugInConfiguration.CustomConfiguration = configuration.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Creates the drop levels of the monsters on the classic server: the monsters of Aida 2 drop like their counterparts in the first part.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <returns>The configuration of the <see cref="MonsterDropLevelsPlugIn"/>.</returns>
    public static MonsterDropLevelsConfiguration CreateMonsterDropLevelsConfiguration(GameConfiguration gameConfiguration)
        => new() { Monsters = ClassicAida2.CreateDropLevels(gameConfiguration).ToList() };

    /// <summary>
    /// Adds the excellent item drop levels of a map to the configuration of the <see cref="MapExcellentDropLevelsPlugIn"/>,
    /// if the map doesn't have any yet. The drop levels of the other maps are kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="mapNumber">The number of the map.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void AddExcellentDropLevels(GameConfiguration gameConfiguration, short mapNumber, ReferenceHandler referenceHandler)
    {
        if (Find<MapExcellentDropLevelsPlugIn>(gameConfiguration) is not { } plugInConfiguration
            || plugInConfiguration.GetConfiguration<MapExcellentDropLevelsConfiguration>(referenceHandler) is not { } configuration
            || configuration.Maps.Any(m => m.MapNumber == mapNumber))
        {
            return;
        }

        configuration.Maps.Add(new()
        {
            MapNumber = mapNumber,
            MinimumDropLevel = HighMapsMinimumExcellentDropLevel,
            MaximumDropLevel = HighMapsMaximumExcellentDropLevel,
        });
        plugInConfiguration.SetConfiguration(configuration, referenceHandler);
    }

    /// <summary>
    /// Adds the bosses and the PvP spots of a map to the configurations of the <see cref="BossResetDamagePlugIn"/> and the
    /// <see cref="PvpSpotsPlugIn"/>, if they aren't there yet. The other settings, e.g. the maximum damage per hit, are kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="mapNumber">The number of the map.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void AddBossRules(GameConfiguration gameConfiguration, short mapNumber, ReferenceHandler referenceHandler)
    {
        if (Find<BossResetDamagePlugIn>(gameConfiguration) is { } bossRules
            && bossRules.GetConfiguration<BossResetDamageConfiguration>(referenceHandler) is { } bossConfiguration)
        {
            foreach (var boss in ClassicBosses.Bosses.Where(b => b.MapNumber == mapNumber && !bossConfiguration.Bosses.Any(e => e.MonsterNumber == b.MonsterNumber && e.MapNumber == mapNumber)))
            {
                bossConfiguration.Bosses.Add(new BossResetDamageBoss { MonsterNumber = boss.MonsterNumber, MapNumber = mapNumber });
            }

            bossRules.SetConfiguration(bossConfiguration, referenceHandler);
        }

        if (Find<PvpSpotsPlugIn>(gameConfiguration) is { } pvpSpots
            && pvpSpots.GetConfiguration<PvpSpotsConfiguration>(referenceHandler) is { } pvpConfiguration
            && pvpConfiguration.Spots.All(s => s.MapNumber != mapNumber))
        {
            foreach (var spot in ClassicPvpSpots.Create(gameConfiguration).Where(s => s.MapNumber == mapNumber))
            {
                pvpConfiguration.Spots.Add(spot);
            }

            pvpSpots.SetConfiguration(pvpConfiguration, referenceHandler);
        }
    }

    /// <summary>
    /// Sets the experience multipliers of the characters below the specified number of resets to the ones of the default configuration
    /// (see <see cref="ResetExperienceRateConfiguration.CreateDefault"/>). The multipliers from this number of resets on are kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="belowResets">The number of resets.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void SetExperienceOfFirstResets(GameConfiguration gameConfiguration, int belowResets, ReferenceHandler referenceHandler)
    {
        if (Find<ResetExperienceRatePlugIn>(gameConfiguration) is not { } plugInConfiguration
            || plugInConfiguration.GetConfiguration<ResetExperienceRateConfiguration>(referenceHandler) is not { } configuration)
        {
            return;
        }

        // The multiplier at the limit is made explicit, in case that the kept tiers begin below it.
        var multiplierAtLimit = configuration.GetMultiplier(belowResets);
        var kept = configuration.Tiers.Where(t => t.MinimumResetCount > belowResets).OrderBy(t => t.MinimumResetCount).ToList();
        configuration.Tiers = ResetExperienceRateConfiguration.CreateDefault().Tiers.Where(t => t.MinimumResetCount < belowResets)
            .Append(new ResetExperienceRateConfiguration.ExperienceRateTier { MinimumResetCount = belowResets, Multiplier = multiplierAtLimit })
            .Concat(kept)
            .ToList();
        plugInConfiguration.SetConfiguration(configuration, referenceHandler);
    }

    /// <summary>
    /// Changes experience multipliers of the <see cref="ResetExperienceRatePlugIn"/>. A multiplier which isn't the expected one
    /// was changed by hand, and is kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    /// <param name="changes">The minimum reset counts of the tiers with their expected and new multipliers.</param>
    public static void ChangeExperienceMultipliers(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler, params (int Resets, float Expected, float New)[] changes)
    {
        if (Find<ResetExperienceRatePlugIn>(gameConfiguration) is not { } plugInConfiguration
            || plugInConfiguration.GetConfiguration<ResetExperienceRateConfiguration>(referenceHandler) is not { } configuration)
        {
            return;
        }

        var isChanged = false;
        foreach (var (resets, expected, multiplier) in changes)
        {
            foreach (var tier in configuration.Tiers.Where(t => t.MinimumResetCount == resets && Math.Abs(t.Multiplier - expected) < 0.0001f))
            {
                tier.Multiplier = multiplier;
                isChanged = true;
            }
        }

        if (isChanged)
        {
            plugInConfiguration.SetConfiguration(configuration, referenceHandler);
        }
    }

    /// <summary>
    /// Lets the command <c>/npc</c> open the store of the <see cref="NpcCommandMerchantNumber"/> on every map, if no merchant
    /// is chosen yet. Without one, the command does nothing. The other settings of the command are kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler, which writes the merchant as a reference to its id.</param>
    public static void SetMerchantOfNpcCommand(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler)
    {
        if (Find<NpcChatCommandPlugIn>(gameConfiguration) is not { } plugInConfiguration
            || gameConfiguration.Monsters.FirstOrDefault(m => m.Number == NpcCommandMerchantNumber) is not { MerchantStore: not null } merchant
            || plugInConfiguration.CustomConfiguration?.Contains("\"$ref\"", StringComparison.Ordinal) is true)
        {
            return;
        }

        var configuration = plugInConfiguration.GetConfiguration<NpcChatCommandPlugIn.NpcChatCommandConfiguration>(referenceHandler)
            ?? new NpcChatCommandPlugIn.NpcChatCommandConfiguration();
        configuration.OpenMerchantNpc = merchant;
        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(configuration, referenceHandler);
    }

    /// <summary>
    /// Lets the players enter the Devil Square, the Blood Castle and the Chaos Castle as often as they want,
    /// see <see cref="EventEntriesPerIpAndDay"/>. The other settings of the <see cref="EventAccountsPerIpPlugIn"/> are kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void RemoveEventEntryLimit(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<EventAccountsPerIpPlugIn>(gameConfiguration) is not { IsActive: true } plugInConfiguration
            || plugInConfiguration.GetConfiguration<EventAccountsPerIpConfiguration>(referenceHandler) is not { } configuration)
        {
            // Without the plugin, every account could enter each event only once per day.
            ActivateEventAccountsPerIp(gameConfiguration, context, referenceHandler);
            return;
        }

        configuration.MaximumEntriesPerIpAndDay = EventEntriesPerIpAndDay;
        plugInConfiguration.SetConfiguration(configuration, referenceHandler);
    }

    /// <summary>
    /// Activates the <see cref="MapExcellentDropLevelsPlugIn"/> with the excellent item drop levels of Tarkan, Icarus and Aida,
    /// see <see cref="CreateExcellentDropLevelsConfiguration"/>, and creates its plugin configuration if it doesn't exist yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivateExcellentDropLevels(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<MapExcellentDropLevelsPlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(MapExcellentDropLevelsPlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(CreateExcellentDropLevelsConfiguration(), referenceHandler);
    }

    /// <summary>
    /// Activates the <see cref="MonsterDropLevelsPlugIn"/> with the monsters of Aida 2, see <see cref="CreateMonsterDropLevelsConfiguration"/>,
    /// and creates its plugin configuration if it doesn't exist yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivateMonsterDropLevels(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<MonsterDropLevelsPlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(MonsterDropLevelsPlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(CreateMonsterDropLevelsConfiguration(gameConfiguration), referenceHandler);
    }

    /// <summary>
    /// Activates the <see cref="ExcellentOptionRatesPlugIn"/> for the excellent items of the drops and of the Boxes of Kundun:
    /// three options with 5 %, otherwise two options with 25 %, and luck with 50 %, like the item exchange,
    /// and creates its plugin configuration if it doesn't exist yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivateExcellentOptionRates(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<ExcellentOptionRatesPlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(ExcellentOptionRatesPlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(CreateExcellentOptionRatesConfiguration(), referenceHandler);
    }

    /// <summary>
    /// Activates the <see cref="PveBuffPlugIn"/>, and creates its plugin configuration if it doesn't exist yet.
    /// Factors which were already changed in the admin panel are kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivatePveBuff(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<PveBuffPlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(PveBuffPlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
        if (string.IsNullOrEmpty(plugInConfiguration.CustomConfiguration))
        {
            plugInConfiguration.SetConfiguration(new PveBuffConfiguration(), referenceHandler);
        }
    }

    /// <summary>
    /// Raises the damage which players with the PvE buff deal to monsters from the previous default of 20% more to the current one,
    /// see <see cref="PveBuffConfiguration.DealtDamageFactor"/>. A factor which was already changed in the admin panel is kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void RaisePveBuffDamage(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler)
    {
        const float previousFactor = 1.2f;
        if (Find<PveBuffPlugIn>(gameConfiguration) is { } plugInConfiguration
            && plugInConfiguration.GetConfiguration<PveBuffConfiguration>(referenceHandler) is { DealtDamageFactor: previousFactor } factors)
        {
            factors.DealtDamageFactor = new PveBuffConfiguration().DealtDamageFactor;
            plugInConfiguration.SetConfiguration(factors, referenceHandler);
        }
    }

    /// <summary>
    /// Activates the <see cref="MonsterDamageByClassPlugIn"/> with the factors of the <see cref="ClassicClassBalance"/>,
    /// and creates its plugin configuration if it doesn't exist yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivateMonsterDamageByClass(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<MonsterDamageByClassPlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(MonsterDamageByClassPlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(ClassicClassBalance.CreateMonsterDamageConfiguration(), referenceHandler);
    }

    /// <summary>
    /// Activates the <see cref="BossResetDamagePlugIn"/> with the bosses and the damage limit of the <see cref="ClassicBosses"/>,
    /// and creates its plugin configuration if it doesn't exist yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    /// <param name="keepMaxDamage">If set to <c>true</c>, the maximum damage of an existing configuration is kept, because the server owner may have changed it.</param>
    public static void ActivateBossResetDamage(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler, bool keepMaxDamage = false)
    {
        if (Find<BossResetDamagePlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(BossResetDamagePlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
        var configuration = ClassicBosses.CreateResetDamageConfiguration();
        if (keepMaxDamage && plugInConfiguration.GetConfiguration<BossResetDamageConfiguration>(referenceHandler) is { MaxDamage: > 0 } existing)
        {
            configuration.MaxDamage = existing.MaxDamage;
        }

        plugInConfiguration.SetConfiguration(configuration, referenceHandler);
    }

    /// <summary>
    /// Activates the <see cref="UnlockedCharacterClassesPlugIn"/>, so every account can create a Magic Gladiator,
    /// and creates its plugin configuration if it doesn't exist yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivateUnlockedCharacterClasses(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<UnlockedCharacterClassesPlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(UnlockedCharacterClassesPlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(new UnlockedCharacterClassesConfiguration(), referenceHandler);
    }

    /// <summary>
    /// Activates the <see cref="MedalMerchantPlugIn"/> with its default prices,
    /// and creates its plugin configuration if it doesn't exist yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivateMedalMerchant(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<MedalMerchantPlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(MedalMerchantPlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(MedalMerchantConfiguration.CreateDefault(), referenceHandler);
    }

    /// <summary>
    /// Resets the boss list of the <see cref="BossMapMarkersPlugIn"/>, which is also the list of the <see cref="BossesChatCommandPlugIn"/>,
    /// to their defaults, which are only the field bosses: Balrog, Hydra, Zaikan, Death Beam Knight, Dark Phoenix and Hell Maine.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ResetBossLists(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler)
    {
        Find<BossMapMarkersPlugIn>(gameConfiguration)?.SetConfiguration(new BossMapMarkersConfiguration(), referenceHandler);
    }

    /// <summary>
    /// Activates the <see cref="ItemLevelLimitPlugIn"/> with its default limit (+11),
    /// and creates its plugin configuration if it doesn't exist yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivateItemLevelLimit(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<ItemLevelLimitPlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(ItemLevelLimitPlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(new ItemLevelLimitConfiguration(), referenceHandler);
    }

    /// <summary>
    /// Activates the <see cref="BossAndBoxAnnouncementsPlugIn"/> with its default bosses and boxes (Box of Kundun +4 and +5),
    /// and creates its plugin configuration if it doesn't exist yet.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="context">The context which creates the plugin configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ActivateBossAndBoxAnnouncements(GameConfiguration gameConfiguration, IContext context, ReferenceHandler referenceHandler)
    {
        if (Find<BossAndBoxAnnouncementsPlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            var typeId = typeof(BossAndBoxAnnouncementsPlugIn).GUID;
            plugInConfiguration = context.CreateNew<PlugInConfiguration>();
            plugInConfiguration.SetGuid(typeId);
            plugInConfiguration.TypeId = typeId;
            gameConfiguration.PlugInConfigurations.Add(plugInConfiguration);
        }

        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(new BossAndBoxAnnouncementsConfiguration(), referenceHandler);
    }

    /// <summary>
    /// Sets the tiers of the <see cref="ItemExchangeChatCommandPlugIn"/> to the defaults, and the number of required items to 3.
    /// The chances of the options are kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void ApplyItemExchangeTiers(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler)
    {
        if (Find<ItemExchangeChatCommandPlugIn>(gameConfiguration) is not { } plugInConfiguration)
        {
            return;
        }

        var configuration = plugInConfiguration.GetConfiguration<ItemExchangeConfiguration>(referenceHandler) ?? new ItemExchangeConfiguration();
        configuration.RequiredItems = new ItemExchangeConfiguration().RequiredItems;
        configuration.Tiers = ItemExchangeConfiguration.CreateDefaultTiers();
        plugInConfiguration.SetConfiguration(configuration, referenceHandler);
    }

    /// <summary>
    /// Adds an item to the lowest tier of the <see cref="ItemExchangeChatCommandPlugIn"/>, unless a tier already gives it.
    /// The other tiers, items and chances are kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    /// <param name="itemName">The name of the item, e.g. 'Kris'.</param>
    public static void AddItemExchangeLowTarget(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler, string itemName)
    {
        if (Find<ItemExchangeChatCommandPlugIn>(gameConfiguration) is not { } plugInConfiguration
            || plugInConfiguration.GetConfiguration<ItemExchangeConfiguration>(referenceHandler) is not { } configuration
            || configuration.FindTier(itemName) is not null
            || configuration.Tiers.MinBy(tier => tier.MinimumDropLevel) is not { } lowestTier)
        {
            return;
        }

        lowestTier.TargetItems.Add(itemName);
        plugInConfiguration.SetConfiguration(configuration, referenceHandler);
    }

    /// <summary>
    /// Removes an item from all tiers of the <see cref="ItemExchangeChatCommandPlugIn"/>.
    /// The tiers, the other items and the chances are kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    /// <param name="itemName">The name of the item, e.g. 'Dragon Shield'.</param>
    public static void RemoveItemExchangeTarget(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler, string itemName)
    {
        if (Find<ItemExchangeChatCommandPlugIn>(gameConfiguration) is not { } plugInConfiguration
            || plugInConfiguration.GetConfiguration<ItemExchangeConfiguration>(referenceHandler) is not { } configuration
            || configuration.FindTier(itemName) is null)
        {
            return;
        }

        foreach (var tier in configuration.Tiers)
        {
            tier.TargetItems = tier.TargetItems.Where(name => !string.Equals(name, itemName, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        plugInConfiguration.SetConfiguration(configuration, referenceHandler);
    }

    /// <summary>
    /// Adds the tiers of the Boxes of Kundun +3, +4 and +5 to the <see cref="ItemExchangeChatCommandPlugIn"/>, unless it already has them.
    /// Their items are removed from the other tiers, which would take cheaper items for them. The other items and chances are kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    public static void AddItemExchangeBoxOfKundunTiers(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler)
    {
        if (Find<ItemExchangeChatCommandPlugIn>(gameConfiguration) is not { } plugInConfiguration
            || plugInConfiguration.GetConfiguration<ItemExchangeConfiguration>(referenceHandler) is not { } configuration)
        {
            return;
        }

        var newTiers = ItemExchangeConfiguration.CreateBoxOfKundunTiers()
            .Where(tier => configuration.Tiers.All(existing => existing.BoxOfKundunLevel != tier.BoxOfKundunLevel))
            .ToList();
        if (newTiers.Count == 0)
        {
            return;
        }

        var newItems = newTiers.SelectMany(tier => tier.TargetItems).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var tier in configuration.Tiers)
        {
            tier.TargetItems = tier.TargetItems.Where(name => !newItems.Contains(name)).ToList();
        }

        configuration.Tiers = [.. configuration.Tiers, .. newTiers];
        plugInConfiguration.SetConfiguration(configuration, referenceHandler);
    }

    /// <summary>
    /// Deactivates the <see cref="RaklionPlugIn"/>, because the maps of the event (La Cleon and its hatchery) are removed.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void DeactivateRaklion(GameConfiguration gameConfiguration)
    {
        SetActive(gameConfiguration, false, [typeof(RaklionPlugIn)]);
    }

    /// <summary>
    /// Deactivates the <see cref="CrywolfPlugIn"/>: the players can't take part in the defense of the Crywolf Fortress,
    /// because its warp is for game masters only, but the event announced the attack of Balgass to all players
    /// and let Balgass occupy the fortress without a fight.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void DeactivateCrywolf(GameConfiguration gameConfiguration)
    {
        SetActive(gameConfiguration, false, [typeof(CrywolfPlugIn)]);
    }

    /// <summary>
    /// Deactivates the <see cref="StartingInventoryExtensionsPlugIn"/>, so that new characters start without inventory extensions.
    /// Existing characters keep the extensions which they already have.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void DeactivateStartingInventoryExtensions(GameConfiguration gameConfiguration)
    {
        if (Find<StartingInventoryExtensionsPlugIn>(gameConfiguration) is { } plugInConfiguration)
        {
            plugInConfiguration.IsActive = false;
        }
    }

    /// <summary>
    /// Creates the reset configuration of the classic server:
    /// the first reset requires level 350, each further one 10 more, up to 400 from the fifth reset on.
    /// The character starts again at level 10. The resets are limited to <see cref="MaximumResets"/>; there is no daily server reset limit,
    /// because the experience rate by resets already slows the characters down. It can be started in the admin panel (server reset limit start).
    /// The stats are reset and the character gets <see cref="ClassicPointsPerReset"/> points per reset count, e.g. 1500 points after the third reset.
    /// </summary>
    /// <returns>The reset configuration.</returns>
    public static ResetConfiguration CreateResetConfiguration()
    {
        var configuration = new ResetConfiguration
        {
            RequiredLevel = 350,
            RequiredLevelIncreasePerReset = 10,
            MaximumRequiredLevel = 400,
            LevelAfterReset = 10,
            RequiredMoney = 0,
            MultiplyRequiredMoneyByResetCount = false,
            ResetStats = true,
            ReplacePointsPerReset = true,
            MultiplyPointsByResetCount = true,
            PointsPerReset = ClassicPointsPerReset,
            ResetLimit = MaximumResets,
            ServerResetLimitStart = null,
            ServerResetLimitInitial = 1,
            ServerResetLimitIncreasePerDay = 1,
            MoveHome = true,
            LogOut = true,
        };

        return configuration;
    }

    /// <summary>
    /// Replaces the former default reset points of the <see cref="ResetFeaturePlugIn"/> (tiers of 2000, 1500 and 1000 points)
    /// by <see cref="ClassicPointsPerReset"/> points multiplied with the reset count. The other reset settings are kept.
    /// A configuration whose points were changed by hand is kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    /// <returns><c>True</c>, if the configuration was replaced.</returns>
    public static bool ReplaceTieredResetPoints(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler)
    {
        if (Find<ResetFeaturePlugIn>(gameConfiguration) is not { } plugInConfiguration
            || plugInConfiguration.GetConfiguration<ResetConfiguration>(referenceHandler) is not { } configuration
            || !HasFormerDefaultPointTiers(configuration))
        {
            return false;
        }

        configuration.PointsTiers.Clear();
        configuration.PointsPerReset = ClassicPointsPerReset;
        configuration.MultiplyPointsByResetCount = true;
        configuration.ReplacePointsPerReset = true;
        plugInConfiguration.SetConfiguration(configuration, referenceHandler);
        return true;
    }

    private static bool HasFormerDefaultPointTiers(ResetConfiguration configuration)
    {
        var tiers = configuration.PointsTiers
            .OrderBy(t => t.MinimumResetCount)
            .Select(t => (t.MinimumResetCount, t.PointsGranted))
            .ToList();
        return tiers.SequenceEqual([(1, 2000), (2, 1500), (5, 1000)]);
    }

    /// <summary>
    /// Replaces the first default configuration of the <see cref="ResetExperienceRatePlugIn"/>, which held
    /// absolute rates (540 at zero resets) and therefore multiplied the configured experience rate by up to 540,
    /// with the current default of relative multipliers. A configuration which was changed by hand is kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="referenceHandler">The reference handler.</param>
    /// <returns><c>True</c>, if the configuration was replaced.</returns>
    public static bool ReplaceAbsoluteResetExperienceRates(GameConfiguration gameConfiguration, ReferenceHandler referenceHandler)
    {
        const float firstAbsoluteDefaultRate = 540;
        if (Find<ResetExperienceRatePlugIn>(gameConfiguration) is not { } plugInConfiguration
            || plugInConfiguration.GetConfiguration<ResetExperienceRateConfiguration>(referenceHandler) is not { } configuration
            || configuration.GetMultiplier(0) != firstAbsoluteDefaultRate)
        {
            return false;
        }

        plugInConfiguration.SetConfiguration(ResetExperienceRateConfiguration.CreateDefault(), referenceHandler);
        return true;
    }

    private static void ApplyStatResetRequirements(PlugInConfiguration plugInConfiguration, ReferenceHandler referenceHandler)
    {
        var configuration = plugInConfiguration.GetConfiguration<StatResetConfiguration>(referenceHandler) ?? new StatResetConfiguration();
        configuration.RequiredLevel = StatResetRequiredLevel;
        configuration.RequiredMoney = StatResetZenCost;
        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(configuration, referenceHandler);
    }

    /// <summary>
    /// Creates the excellent option rates of the drops and the Boxes of Kundun: the ones of the item exchange.
    /// </summary>
    /// <remarks>
    /// The rates were lowered to 0.5 % and 5 % once, but then items with two and three options got too rare.
    /// </remarks>
    private static ExcellentOptionRatesConfiguration CreateExcellentOptionRatesConfiguration() => new()
    {
        ThreeOptionsChance = 5,
        TwoOptionsChance = 25,
        LuckChance = 50,
    };

    private static void ApplyPvpClassBalance(PlugInConfiguration plugInConfiguration, ReferenceHandler referenceHandler)
    {
        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(ClassicPvpClassBalance.CreateConfiguration(), referenceHandler);
    }

    private static void ApplyVipExperience(PlugInConfiguration plugInConfiguration, ReferenceHandler referenceHandler)
    {
        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(new VipExperienceConfiguration { Multiplier = VipExperienceMultiplier }, referenceHandler);
    }

    private static void ApplySpeedLimit(PlugInConfiguration plugInConfiguration, ReferenceHandler referenceHandler)
    {
        plugInConfiguration.IsActive = true;
        plugInConfiguration.SetConfiguration(ClassicSpeedLimit.CreateConfiguration(), referenceHandler);
    }

    private static void SetActive(GameConfiguration gameConfiguration, bool isActive, IEnumerable<Type> plugInTypes)
    {
        foreach (var plugInType in plugInTypes)
        {
            if (gameConfiguration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == plugInType.GUID) is { } plugIn)
            {
                plugIn.IsActive = isActive;
            }
        }
    }

    private static PlugInConfiguration? Find<TPlugIn>(GameConfiguration gameConfiguration)
        => gameConfiguration.PlugInConfigurations.FirstOrDefault(c => c.TypeId == typeof(TPlugIn).GUID);
}
