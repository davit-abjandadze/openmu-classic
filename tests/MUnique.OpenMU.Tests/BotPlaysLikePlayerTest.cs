// <copyright file="BotPlaysLikePlayerTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Bots;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.GameServer.RemoteView.MuHelper;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Checks with the data of the classic server that bots follow the rules of the players: the start of a new character, the
/// costs and the duration of strikes, casts and heals, and the hit shock - and that the offline session of a player stays as it was.
/// </summary>
[TestFixture]
public class BotPlaysLikePlayerTest
{
    private const short TwistingSlashNumber = 41;
    private const short RagefulBlowNumber = 42;
    private const short HealNumber = 26;
    private const short GreaterDefenseNumber = 27;
    private const short MapNumber = 122;
    private const byte DarkKnightNumber = 4;
    private const byte FairyElfNumber = 8;

    /// <summary>A monster with so much health that it survives each test.</summary>
    private const short HydraNumber = 49;
    private const short HanzoNumber = 251;

    private static readonly Point Position = new(30, 30);

    private readonly List<OfflinePlayer> _players = [];
    private readonly List<Monster> _monsters = [];
    private GameConfiguration _configuration = null!;
    private InMemoryPersistenceContextProvider _contextProvider = null!;
    private IGameContext _gameContext = null!;
    private GameMap _map = null!;

    /// <summary>
    /// Creates the classic data and an empty map, once for all tests.
    /// </summary>
    /// <returns>The task.</returns>
    [OneTimeSetUp]
    public async Task CreateGameAsync()
    {
        this._contextProvider = new InMemoryPersistenceContextProvider();
        await new ClassicDataInitialization(this._contextProvider, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);
        using var context = this._contextProvider.CreateNewContext();
        this._configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).Single();
        foreach (var plugIn in this._configuration.PlugInConfigurations.Where(c => c.TypeId == typeof(GameLogic.CastleSiege.CastleSiegePlugIn).GUID))
        {
            plugIn.IsActive = false;
        }

        var definition = new BasicModel.GameMapDefinition { Number = MapNumber, Name = "Bot test", TerrainData = new byte[ushort.MaxValue + 3] };
        definition.ExitGates.Add(new BasicModel.ExitGate { Map = definition, X1 = 20, Y1 = 20, X2 = 22, Y2 = 22, IsSpawnGate = true });
        definition.SafezoneMap = definition;
        this._configuration.Maps.Add(definition);

        var mapInitializer = new MapInitializer(this._configuration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var plugInManager = new PlugInManager(this._configuration.PlugInConfigurations, NullLoggerFactory.Instance, null, new Persistence.Initialization.Updates.ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        var gameContext = new GameContext(this._configuration, this._contextProvider, mapInitializer, NullLoggerFactory.Instance, plugInManager, NullDropGenerator.Instance, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;
        this._gameContext = gameContext;
        plugInManager.ReadConfigurations(this._configuration.PlugInConfigurations);
        plugInManager.DeactivatePlugIn<OlympiadPlugIn>(); // Its files are shared by all game contexts of the process.
        this._map = (await gameContext.GetMapAsync((ushort)MapNumber).ConfigureAwait(false))!;
    }

    /// <summary>
    /// Removes the characters and monsters of the test from the shared map.
    /// </summary>
    /// <returns>The task.</returns>
    [TearDown]
    public async Task ClearMapAsync()
    {
        foreach (var player in this._players)
        {
            await player.MagicEffectList.ClearAllEffectsAsync().ConfigureAwait(false);
            await player.StopWalkingAsync().ConfigureAwait(false);
            await this._map.RemoveAsync(player).ConfigureAwait(false);
        }

        foreach (var monster in this._monsters)
        {
            await this._map.RemoveAsync(monster).ConfigureAwait(false);
        }

        this._players.Clear();
        this._monsters.Clear();
    }

    /// <summary>
    /// Tests that every generated bot starts like the new character of a player, although the classic server has resets: at
    /// level 1, without resets and points, with the base stats of its class and with nothing but the first items of the class.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task EveryBotStartsAtLevelOneWithoutResetsAsync()
    {
        const int accounts = 15;
        var created = await new BotGenerator(this._gameContext, NullLogger.Instance).EnsureBotsAsync(accounts, 1).ConfigureAwait(false);
        Assert.That(created, Is.EqualTo(accounts));

        using var context = this._contextProvider.CreateNewPlayerContext(this._configuration);
        for (var i = 1; i <= accounts; i++)
        {
            var account = await context.GetAccountByLoginNameAsync(BotGenerator.GetLoginName(i)).ConfigureAwait(false);
            var character = account!.Characters.Single();
            Assert.Multiple(() =>
            {
                Assert.That(character.Attributes.Single(a => a.Definition == Stats.Level).Value, Is.EqualTo(1));
                Assert.That(character.Attributes.Single(a => a.Definition == Stats.Resets).Value, Is.Zero);
                Assert.That(character.LevelUpPoints, Is.Zero);
                Assert.That(character.Experience, Is.EqualTo(this._gameContext.ExperienceTable[1]));
                foreach (var stat in character.CharacterClass!.StatAttributes.Where(s => s.IncreasableByPlayer))
                {
                    Assert.That(character.Attributes.Single(a => a.Definition == stat.Attribute).Value, Is.EqualTo(stat.BaseValue), stat.Attribute!.Designation?.ToString());
                }

                var ofPlayer = this.CreateCharacterOfPlayer(character.CharacterClass!);
                Assert.That(character.Inventory!.Items.Select(Describe), Is.EquivalentTo(ofPlayer.Inventory!.Items.Select(Describe)), "first items");
                Assert.That(character.Inventory.Money, Is.EqualTo(ofPlayer.Inventory.Money), "zen");
                Assert.That(character.InventoryExtensions, Is.EqualTo(ofPlayer.InventoryExtensions), "inventory extensions");
            });
        }
    }

    /// <summary>
    /// Tests that the stats of a bot grow by the points of its level only, and that no level brings it wings or potions.
    /// </summary>
    /// <param name="level">The level of the bot.</param>
    /// <returns>The task.</returns>
    [TestCase(50)]
    [TestCase(180)]
    [TestCase(280)]
    [TestCase(400)]
    public async Task LevelGivesPointsButNoGiftsAsync(int level)
    {
        var bot = (BotPlayer)await this.CreatePlayerAsync(DarkKnightNumber, true).ConfigureAwait(false);
        var character = bot.SelectedCharacter!;
        var stats = character.CharacterClass!.StatAttributes.Where(s => s.IncreasableByPlayer).ToList();
        var before = stats.Sum(s => (long)bot.Attributes![s.Attribute!]);
        var itemsBefore = bot.Inventory!.Items.Count();
        var points = (level - 1) * 5;
        bot.Attributes![Stats.Level] = level;
        character.LevelUpPoints = points;

        BotSkillProgressionPlugIn.CatchUpPendingProgress(bot);
        await bot.DrainPendingBotActionsAsync().ConfigureAwait(false);

        Assert.Multiple(() =>
        {
            Assert.That(stats.Sum(s => (long)bot.Attributes[s.Attribute!]) + character.LevelUpPoints, Is.EqualTo(before + points));
            Assert.That(bot.Inventory.GetItem(InventoryConstants.WingsSlot), Is.Null);
            Assert.That(bot.Inventory.Items.Count(), Is.EqualTo(itemsBefore));
            Assert.That(character.CharacterClass!.IsMasterClass, Is.False);
        });
    }

    /// <summary>
    /// Tests that a weak bot joins the fight of its party against a monster which it could not kill alone.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task WeakBotFightsWithItsPartyAsync()
    {
        var elf = await this.CreatePlayerAsync(FairyElfNumber, true).ConfigureAwait(false);
        var knight = await this.CreatePlayerAsync(DarkKnightNumber, true).ConfigureAwait(false);
        knight.Attributes![Stats.BaseStrength] = 2000;
        elf.Attributes![Stats.BaseVitality] = 3000;
        elf.Attributes[Stats.BaseStrength] = 30;
        elf.Attributes[Stats.BaseAgility] = 30;
        elf.Attributes[Stats.BaseEnergy] = 30;
        var tooStrongForTheElf = this._configuration.Monsters
            .Where(m => m.ObjectKind == NpcObjectKind.Monster && !CombatHandler.IsSafeTarget(elf, m) && CombatHandler.IsSafeTarget(knight, m))
            .ToList();
        Assert.That(tooStrongForTheElf, Is.Not.Empty);
        var party = this._gameContext.PartyManager.CreateParty();
        await party.AddAsync(knight).ConfigureAwait(false);
        await party.AddAsync(elf).ConfigureAwait(false);

        var joined = tooStrongForTheElf.Where(m => CombatHandler.IsSafeTarget(elf, m)).ToList();
        Assert.That(joined, Is.Not.Empty);

        knight.Position = new Point(200, 200);
        Assert.That(joined.Where(m => CombatHandler.IsSafeTarget(elf, m)), Is.Empty, "the knight is too far away");
        await party.KickMySelfAsync(elf).ConfigureAwait(false);
    }

    /// <summary>
    /// Tests that an archer pays for its new arrows, and gets none without the zen for them.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ArcherPaysForArrowsAsync()
    {
        var bot = await this.CreatePlayerAsync(FairyElfNumber, true).ConfigureAwait(false);
        var bow = bot.PersistenceContext.CreateNew<Item>();
        bow.Definition = this._configuration.Items.Single(i => i is { Group: 4, Number: 0 });
        bow.Durability = bow.Definition!.Durability;
        foreach (var slot in new[] { InventoryConstants.LeftHandSlot, InventoryConstants.RightHandSlot })
        {
            if (bot.Inventory!.GetItem(slot) is { } worn)
            {
                await bot.Inventory.RemoveItemAsync(worn).ConfigureAwait(false);
            }
        }

        await bot.Inventory!.AddItemAsync(InventoryConstants.RightHandSlot, bow).ConfigureAwait(false);

        bot.Money = 0;
        await BotAmmunitionHandler.EnsureAmmunitionAsync(bot).ConfigureAwait(false);
        Assert.That(bot.Inventory.EquippedAmmunitionItem, Is.Null, "no zen, no arrows");

        bot.Money = 1_000_000;
        await BotAmmunitionHandler.EnsureAmmunitionAsync(bot).ConfigureAwait(false);
        Assert.That(bot.Inventory.EquippedAmmunitionItem, Is.Not.Null);
        Assert.That(bot.Money, Is.LessThan(1_000_000));

        var money = bot.Money;
        await BotAmmunitionHandler.EnsureAmmunitionAsync(bot).ConfigureAwait(false);
        Assert.That(bot.Money, Is.EqualTo(money), "a full quiver costs nothing");
    }

    /// <summary>
    /// Tests that a bot buys the best gear which it can wear and pay for, and nothing without zen.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task KnightBuysBetterGearAsync()
    {
        var bot = await this.CreatePlayerAsync(DarkKnightNumber, true).ConfigureAwait(false);
        var smith = this._configuration.Monsters.Single(m => m.Number == HanzoNumber);
        var position = new Point((byte)(Position.X + 2), Position.Y);
        var spawnArea = new MonsterSpawnArea
        {
            MonsterDefinition = smith,
            GameMap = this._map.Definition,
            X1 = position.X,
            X2 = position.X,
            Y1 = position.Y,
            Y2 = position.Y,
            Quantity = 1,
        };
        var merchant = new NonPlayerCharacter(spawnArea, smith, this._map);
        merchant.Initialize();
        await this._map.AddAsync(merchant).ConfigureAwait(false);
        try
        {
            bot.Money = 0;
            Assert.That(BotShoppingHandler.HasGearOffer(bot, this._map), Is.False, "no zen, no gear");

            const int money = 1_000_000;
            bot.Money = money;
            Assert.That(BotShoppingHandler.HasGearOffer(bot, this._map), Is.True);
            await BotShoppingHandler.TryTradeAsync(bot, this._map, merchant.Position).ConfigureAwait(false);

            var bought = bot.Inventory!.Items.Where(i => i.ItemSlot >= InventoryConstants.EquippableSlotsCount && i.Definition!.Group < 12).ToList();
            Assert.That(bought, Is.Not.Empty);
            Assert.That(bot.Money, Is.LessThan(money));
            Assert.That(bought.Select(i => Math.Max((int)i.Definition!.Group, 5)), Is.Unique, "one weapon and one of each armor part");
            foreach (var _ in bought)
            {
                await BotEquipmentHandler.TryEquipUpgradesAsync(bot).ConfigureAwait(false);
            }

            Assert.That(bought.Select(i => i.ItemSlot), Has.All.LessThan(InventoryConstants.EquippableSlotsCount), "it wears them");
        }
        finally
        {
            await this._map.RemoveAsync(merchant).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Tests that a bot can't become a master on a server where the master classes are switched off for the players.
    /// </summary>
    [Test]
    public void InactiveMasterClassIsOutOfReach()
    {
        foreach (var characterClass in this._configuration.CharacterClasses.Where(c => c.NextGenerationClass is { IsMasterClass: true }))
        {
            Assert.That(characterClass.NextGenerationClass!.IsActive, Is.False, "precondition of the classic server");
            Assert.That(BotProgression.GetMasterEvolutionTarget(characterClass), Is.Null, characterClass.Name.ToString());
        }
    }

    /// <summary>
    /// Tests that the configuration of a running server, which still has the removed option for a higher start, can be read.
    /// </summary>
    [Test]
    public void ConfigurationWithRemovedStartOptionIsReadable()
    {
        var stored = new PlugInConfiguration { CustomConfiguration = """{"Enabled":true,"StartAsFreshCharacters":false,"NumberOfAccounts":15}""" };

        var configuration = stored.GetConfiguration<BotConfiguration>(null);

        Assert.That(configuration, Is.Not.Null);
        Assert.That(configuration!.Enabled, Is.True);
        Assert.That(configuration.NumberOfAccounts, Is.EqualTo(15));
    }

    /// <summary>
    /// Tests that a bot strikes once per motion, like a game client, and only while it stands.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task BotStrikesOncePerMotionAsync()
    {
        var bot = (BotPlayer)await this.CreatePlayerAsync(DarkKnightNumber, true).ConfigureAwait(false);
        var monster = await this.CreateMonsterAsync().ConfigureAwait(false);
        var handler = CreateCombatHandler(bot, new MuHelperSettings { HuntingRange = 3, BasicSkillId = TwistingSlashNumber, FallbackBasicAttack = true });

        var before = Environment.TickCount64;
        await handler.PerformAttackAsync().ConfigureAwait(false);
        var end = bot.BotAttackEnd;
        Assert.That(end - before, Is.GreaterThanOrEqualTo((long)BotAttackTiming.Resolve(bot, null).TotalMilliseconds), "the strike takes its time");

        await handler.PerformAttackAsync().ConfigureAwait(false);
        Assert.That(bot.BotAttackEnd, Is.EqualTo(end), "no second strike during the motion");

        // A strike can miss, so it's repeated until one hits.
        for (var i = 0; i < 100 && monster.Health == (int)monster.Attributes[Stats.MaximumHealth]; i++)
        {
            bot.BotAttackEnd = 0;
            await handler.PerformAttackAsync().ConfigureAwait(false);
        }

        Assert.That(monster.Health, Is.LessThan((int)monster.Attributes[Stats.MaximumHealth]), "the strikes reach the monster");
    }

    /// <summary>
    /// Tests that an area skill costs a bot its mana and ability like a player, while the offline session of a player stays free.
    /// </summary>
    /// <param name="isBot">Whether a bot casts the skill; otherwise, the offline session of a player.</param>
    /// <returns>The task.</returns>
    [TestCase(true)]
    [TestCase(false)]
    public async Task AreaSkillCostsOnlyBotsManaAsync(bool isBot)
    {
        var player = await this.CreatePlayerAsync(DarkKnightNumber, isBot, TwistingSlashNumber).ConfigureAwait(false);
        await this.CreateMonsterAsync().ConfigureAwait(false);
        var skill = this._configuration.Skills.Single(s => s.Number == TwistingSlashNumber);
        var handler = CreateCombatHandler(player, new MuHelperSettings { HuntingRange = 3, BasicSkillId = TwistingSlashNumber });
        var mana = player.Attributes![Stats.CurrentMana];
        var ability = player.Attributes[Stats.CurrentAbility];

        await handler.PerformAttackAsync().ConfigureAwait(false);

        float CostOf(AttributeDefinition attribute) => skill.ConsumeRequirements.Single(r => r.Attribute == attribute).MinimumValue;
        Assert.Multiple(() =>
        {
            Assert.That(mana - player.Attributes[Stats.CurrentMana], Is.EqualTo(isBot ? CostOf(Stats.CurrentMana) : 0));
            Assert.That(ability - player.Attributes[Stats.CurrentAbility], Is.EqualTo(isBot ? CostOf(Stats.CurrentAbility) : 0));
            Assert.That(player.BotAttackEnd > Environment.TickCount64, Is.EqualTo(isBot), "only the bot waits for its motion");
        });
    }

    /// <summary>
    /// Tests that the heal of a bot costs mana and takes its time, and that it isn't cast during another motion, while walking
    /// or without mana.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task HealOfBotCostsManaAndTimeAsync()
    {
        var bot = (BotPlayer)await this.CreatePlayerAsync(FairyElfNumber, true, HealNumber).ConfigureAwait(false);
        var handler = new HealingHandler(bot, new MuHelperSettings { AutoHeal = true, HealThresholdPercent = 50 });
        var skill = this._configuration.Skills.Single(s => s.Number == HealNumber);
        var mana = bot.Attributes![Stats.CurrentMana];
        bot.Attributes[Stats.CurrentHealth] = 1;

        bot.BotAttackEnd = Environment.TickCount64 + 60000;
        await handler.PerformHealthRecoveryAsync().ConfigureAwait(false);
        Assert.That(bot.Attributes[Stats.CurrentHealth], Is.EqualTo(1), "no heal during a motion");
        bot.BotAttackEnd = 0;

        bot.Attributes[Stats.CurrentMana] = 0;
        await handler.PerformHealthRecoveryAsync().ConfigureAwait(false);
        Assert.That(bot.Attributes[Stats.CurrentHealth], Is.EqualTo(1), "no heal without mana");
        bot.Attributes[Stats.CurrentMana] = mana;

        await WalkAsync(bot).ConfigureAwait(false);
        await handler.PerformHealthRecoveryAsync().ConfigureAwait(false);
        Assert.That(bot.Attributes[Stats.CurrentHealth], Is.EqualTo(1), "no heal while walking");
        await bot.StopWalkingAsync().ConfigureAwait(false);

        await handler.PerformHealthRecoveryAsync().ConfigureAwait(false);
        Assert.Multiple(() =>
        {
            Assert.That(bot.Attributes[Stats.CurrentHealth], Is.GreaterThan(1));
            Assert.That(mana - bot.Attributes[Stats.CurrentMana], Is.EqualTo(skill.ConsumeRequirements.Single(r => r.Attribute == Stats.CurrentMana).MinimumValue));
            Assert.That(bot.IsSwinging, Is.True);
        });
    }

    /// <summary>
    /// Tests that the offline session of a player heals as before: also during a motion and while walking, without mana.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task HealOfOfflinePlayerStaysFreeAsync()
    {
        var player = await this.CreatePlayerAsync(FairyElfNumber, false, HealNumber).ConfigureAwait(false);
        player.Attributes![Stats.CurrentHealth] = 1;
        player.Attributes[Stats.CurrentMana] = 0;
        await WalkAsync(player).ConfigureAwait(false);

        await new HealingHandler(player, new MuHelperSettings { AutoHeal = true, HealThresholdPercent = 50 }).PerformHealthRecoveryAsync().ConfigureAwait(false);

        Assert.That(player.Attributes[Stats.CurrentHealth], Is.GreaterThan(1));
    }

    /// <summary>
    /// Tests that a walking bot doesn't buff itself, and that the buff takes its time when it stands.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task BotBuffsOnlyWhileStandingAsync()
    {
        var bot = (BotPlayer)await this.CreatePlayerAsync(FairyElfNumber, true, GreaterDefenseNumber).ConfigureAwait(false);
        var effect = this._configuration.Skills.Single(s => s.Number == GreaterDefenseNumber).MagicEffectDef!;
        var handler = new BuffHandler(bot, new MuHelperSettings { BuffSkill0Id = GreaterDefenseNumber });

        await WalkAsync(bot).ConfigureAwait(false);
        await handler.PerformBuffsAsync().ConfigureAwait(false);
        Assert.That(bot.MagicEffectList.HasEffect(effect), Is.False, "no buff while walking");
        await bot.StopWalkingAsync().ConfigureAwait(false);

        await handler.PerformBuffsAsync().ConfigureAwait(false);
        Assert.That(bot.MagicEffectList.HasEffect(effect), Is.True);
        Assert.That(bot.IsSwinging, Is.True);
    }

    /// <summary>
    /// Tests that only a hit with a shock holds a bot, for the duration of the client's motion, and that Rageful Blow goes on.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task HitShockInterruptsBotAsync()
    {
        var bot = (BotPlayer)await this.CreatePlayerAsync(DarkKnightNumber, true).ConfigureAwait(false);
        var monster = await this.CreateMonsterAsync().ConfigureAwait(false);
        var plugIn = new BotSelfDefensePlugIn();

        plugIn.AttackableGotHit(bot, monster, new HitInfo(10, 0, 0));
        Assert.That(bot.IsSwinging, Is.False, "a hit without a shock");
        plugIn.AttackableGotHit(bot, monster, new HitInfo(0, 0, 0) { TriggersHitShock = true });
        Assert.That(bot.IsSwinging, Is.False, "a miss");

        var shock = new HitInfo(10, 0, 0) { TriggersHitShock = true };
        var before = Environment.TickCount64;
        plugIn.AttackableGotHit(bot, monster, shock);
        var held = bot.BotAttackEnd - before;
        Assert.That(held, Is.InRange(700, 900));

        bot.BeginSwing(this._configuration.Skills.Single(s => s.Number == RagefulBlowNumber));
        var end = bot.BotAttackEnd;
        plugIn.AttackableGotHit(bot, monster, shock);
        Assert.That(bot.BotAttackEnd, Is.EqualTo(end), "Rageful Blow isn't interrupted");
    }

    /// <summary>
    /// Tests the duration of the motions of the support skills and the other skills with an own motion, without any speed and with a speed of 100.
    /// </summary>
    /// <param name="skillNumber">The number of the skill.</param>
    /// <param name="isMagic">Whether the damage of the skill is a spell.</param>
    /// <param name="slow">The expected milliseconds without speed.</param>
    /// <param name="fast">The expected milliseconds with a speed of 100.</param>
    [TestCase(16, true, 828, 490)]
    [TestCase(26, false, 960, 370)]
    [TestCase(27, false, 960, 370)]
    [TestCase(28, false, 960, 370)]
    [TestCase(48, false, 1295, 1295)]
    [TestCase(64, false, 934, 560)]
    [TestCase(65, false, 700, 467)]
    [TestCase(77, false, 1625, 1625)]
    [TestCase(234, false, 849, 849)]
    [TestCase(236, false, 812, 630)]
    [TestCase(237, true, 946, 548)]
    public void SupportAndSpecialSkillsTakeTheirMotion(int skillNumber, bool isMagic, int slow, int fast)
    {
        Assert.That(BotAttackTiming.Duration(skillNumber, isMagic, false, false, 0, 0).TotalMilliseconds, Is.EqualTo(slow));
        Assert.That(BotAttackTiming.Duration(skillNumber, isMagic, false, false, 100, 100).TotalMilliseconds, Is.EqualTo(fast));
    }

    private static CombatHandler CreateCombatHandler(OfflinePlayer player, MuHelperSettings settings)
        => new(player, settings, new MovementHandler(player, settings));

    private static string Describe(Item item) => $"{item.Definition?.Group}/{item.Definition?.Number} +{item.Level} x{item.Durability} @{item.ItemSlot}";

    private static async ValueTask WalkAsync(Player player)
    {
        var from = player.Position;
        var steps = Enumerable.Range(1, 3)
            .Select(i => new WalkingStep { From = new Point((byte)(from.X - i + 1), from.Y), To = new Point((byte)(from.X - i), from.Y), Direction = new Point((byte)(from.X - i + 1), from.Y).GetDirectionTo(new Point((byte)(from.X - i), from.Y)) })
            .ToArray();
        await player.WalkToAsync(steps[^1].To, steps).ConfigureAwait(false);
        Assert.That(player.IsWalking, Is.True);
    }

    /// <summary>
    /// Creates the character which a player of the class starts with (see <see cref="GameLogic.PlayerActions.Character.CreateCharacterAction"/>).
    /// </summary>
    private Character CreateCharacterOfPlayer(CharacterClass characterClass)
    {
        using var context = this._contextProvider.CreateNewPlayerContext(this._configuration);
        var account = context.CreateNew<Account>();
        var character = context.CreateNew<Character>();
        context.InitializeNewCharacter(character, characterClass);
        account.Characters.Add(character);
        this._gameContext.PlugInManager.GetPlugInPoint<ICharacterCreatedPlugIn>()!.CharacterCreated(account, character, context, this._configuration, NullLogger.Instance);
        return character;
    }

    private async ValueTask<OfflinePlayer> CreatePlayerAsync(byte classNumber, bool isBot, params short[] skills)
    {
        var characterClass = this._configuration.CharacterClasses.Single(c => c.Number == classNumber);
        var character = PlayerTestHelper.CreateCharacter(this._gameContext);
        character.CharacterClass = characterClass;
        character.Attributes.Clear();
        foreach (var attributeDefinition in characterClass.StatAttributes)
        {
            character.Attributes.Add(new StatAttribute(attributeDefinition.Attribute!, attributeDefinition.BaseValue));
        }

        character.CurrentMap = this._map.Definition;
        character.PositionX = Position.X;
        character.PositionY = Position.Y;
        var player = isBot ? new BotPlayer(this._gameContext) : new OfflinePlayer(this._gameContext);
        await PlayerTestHelper.EnterWorldAsync(player, character).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.EnteredWorld).ConfigureAwait(false);
        await this._map.AddAsync(player).ConfigureAwait(false);
        this._players.Add(player);
        player.Attributes![Stats.Level] = 400;
        player.Attributes[Stats.BaseStrength] = 1000;
        player.Attributes[Stats.BaseAgility] = 1000;
        player.Attributes[Stats.BaseEnergy] = 1000;
        foreach (var skill in skills)
        {
            await player.SkillList!.AddLearnedSkillAsync(this._configuration.Skills.Single(s => s.Number == skill)).ConfigureAwait(false);
        }

        player.IsAlive = true;
        player.HuntingOrigin = player.Position;
        player.Attributes[Stats.CurrentHealth] = player.Attributes[Stats.MaximumHealth];
        player.Attributes[Stats.CurrentMana] = player.Attributes[Stats.MaximumMana];
        player.Attributes[Stats.CurrentAbility] = player.Attributes[Stats.MaximumAbility];
        return player;
    }

    private async ValueTask<Monster> CreateMonsterAsync()
    {
        var definition = this._configuration.Monsters.Single(m => m.Number == HydraNumber);
        var spawnArea = new MonsterSpawnArea
        {
            MonsterDefinition = definition,
            GameMap = this._map.Definition,
            X1 = (byte)(Position.X + 1),
            X2 = (byte)(Position.X + 1),
            Y1 = Position.Y,
            Y2 = Position.Y,
            Quantity = 1,
        };
        var monster = new Monster(spawnArea, definition, this._map, NullDropGenerator.Instance, new Mock<INpcIntelligence>().Object, this._gameContext.PlugInManager, this._gameContext.PathFinderPool);
        monster.Initialize();
        await this._map.AddAsync(monster).ConfigureAwait(false);
        this._monsters.Add(monster);
        return monster;
    }
}
