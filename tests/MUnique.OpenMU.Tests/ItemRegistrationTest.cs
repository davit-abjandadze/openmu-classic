// <copyright file="ItemRegistrationTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Reflection;
using System.Threading.Tasks;
using Moq;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlayerActions.Items.ItemRegistration;
using MUnique.OpenMU.GameLogic.PlugIns.ItemRegistration;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.NPC;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.GameServer.RemoteView.NPC;

/// <summary>
/// Unit tests for the <see cref="ItemRegistrationAction"/>.
/// </summary>
[TestFixture]
public class ItemRegistrationTest
{
    private ItemRegistrationAction _action = null!;

    /// <summary>
    /// Sets up the test fixture.
    /// </summary>
    [SetUp]
    public void Setup()
    {
        this._action = new ItemRegistrationAction();
    }

    /// <summary>
    /// Tests that nothing happens when the player has no NPC opened.
    /// </summary>
    [Test]
    public async Task RegisterAsync_NoNpcOpened_DoesNothingAsync()
    {
        var player = await CreatePlayerWithPlugInAsync().ConfigureAwait(false);
        player.OpenedNpc = null;

        await this._action.RegisterAsync(player).ConfigureAwait(false);

        var registeredStat = player.SelectedCharacter!.Attributes
            .FirstOrDefault(a => a.Definition == GameLogic.Attributes.Stats.RegisteredRenas);
        Assert.That(registeredStat?.Value ?? 0, Is.EqualTo(0));
    }

    /// <summary>
    /// Tests that a message is displayed when the player opens the NPC but has no matching items in inventory.
    /// </summary>
    [Test]
    public async Task RegisterAsync_NoItemsInInventory_ShowsMessageAsync()
    {
        var player = await CreatePlayerWithPlugInAsync().ConfigureAwait(false);
        var npcMock = new Mock<NonPlayerCharacter>(new MonsterSpawnArea(), new MonsterDefinition { Number = 236 }, player.CurrentMap!);
        player.OpenedNpc = npcMock.Object;

        await this._action.RegisterAsync(player).ConfigureAwait(false);

        var registeredStat = player.SelectedCharacter!.Attributes
            .FirstOrDefault(a => a.Definition == GameLogic.Attributes.Stats.RegisteredRenas);
        Assert.That(registeredStat?.Value ?? 0, Is.EqualTo(0));
    }

    /// <summary>
    /// Tests that registering an item successfully increments the registered items count.
    /// </summary>
    [Test]
    public async Task RegisterAsync_WithItem_IncreasesRegisteredCountAsync()
    {
        var player = await CreatePlayerWithPlugInAsync(requiredItemsCount: 5, rewardZen: 1000000).ConfigureAwait(false);
        var npcMock = new Mock<NonPlayerCharacter>(new MonsterSpawnArea(), new MonsterDefinition { Number = 236 }, player.CurrentMap!);
        player.OpenedNpc = npcMock.Object;

        var renaDefinition = new ItemDefinition
        {
            Group = 14,
            Number = 21,
            Width = 1,
            Height = 1,
        };

        var renaItem = new Item
        {
            Definition = renaDefinition,
            ItemSlot = 12,
        };

        await player.Inventory!.AddItemAsync(12, renaItem).ConfigureAwait(false);

        await this._action.RegisterAsync(player).ConfigureAwait(false);

        var registeredStat = player.SelectedCharacter!.Attributes
            .FirstOrDefault(a => a.Definition == GameLogic.Attributes.Stats.RegisteredRenas);
        var totalStat = player.SelectedCharacter!.Attributes
            .FirstOrDefault(a => a.Definition == GameLogic.Attributes.Stats.TotalRegisteredRenas);

        Assert.That(registeredStat?.Value ?? 0, Is.EqualTo(1));
        Assert.That(totalStat?.Value ?? 0, Is.EqualTo(1));
        Assert.That(player.Inventory.ItemStorage.Items, Is.Not.Contains(renaItem));
    }

    /// <summary>
    /// Tests that one registration takes all pieces of all stacks, gives the zen for each of them and a jewel for every ten.
    /// </summary>
    [Test]
    public async Task RegisterAsync_WithStacks_RegistersAllPiecesAsync()
    {
        var player = await CreatePlayerAtArcherAsync().ConfigureAwait(false);
        var (first, second) = (CreateRena(12), CreateRena(3));
        await player.Inventory!.AddItemAsync(12, first).ConfigureAwait(false);
        await player.Inventory!.AddItemAsync(20, second).ConfigureAwait(false);

        await this._action.RegisterAsync(player).ConfigureAwait(false);

        Assert.That(player.Money, Is.EqualTo(15 * 5_000_000));
        Assert.That(player.Inventory.Items, Does.Not.Contain(first).And.Not.Contain(second));
        Assert.That(GetJewelCount(player), Is.EqualTo(1));
        Assert.That(GetTotal(player), Is.EqualTo(15));
        Assert.That(GetProgress(player), Is.Zero, "each Rena completes the zen reward");
    }

    /// <summary>
    /// Tests that the Renas of earlier visits count for the next jewel.
    /// </summary>
    /// <param name="earlier">The number of Renas which were registered before.</param>
    /// <param name="count">The number of Renas in the inventory.</param>
    /// <param name="expectedJewels">The expected number of jewels.</param>
    [TestCase(0, 9, 0)]
    [TestCase(0, 10, 1)]
    [TestCase(8, 1, 0)]
    [TestCase(8, 2, 1)]
    [TestCase(21, 8, 0)]
    [TestCase(21, 9, 1)]
    [TestCase(5, 67, 7)]
    public async Task RegisterAsync_CountsEarlierRenasForTheJewelAsync(int earlier, byte count, int expectedJewels)
    {
        var player = await CreatePlayerAtArcherAsync().ConfigureAwait(false);
        player.SelectedCharacter!.Attributes.Add(new AttributeSystem.StatAttribute(GameLogic.Attributes.Stats.TotalRegisteredRenas, earlier));
        await player.Inventory!.AddItemAsync(12, CreateRena(count)).ConfigureAwait(false);

        await this._action.RegisterAsync(player).ConfigureAwait(false);

        Assert.That(GetJewelCount(player), Is.EqualTo(expectedJewels));
        Assert.That(player.Inventory.Items.Count(), Is.LessThanOrEqualTo(3), "same jewels lie in one stack");
        Assert.That(GetTotal(player), Is.EqualTo(earlier + count));
        Assert.That(player.Money, Is.EqualTo(count * 5_000_000));
    }

    /// <summary>
    /// Tests that only Renas of level 0 in the bag are taken: not the Sign of Lord (level 3), which the guilds need for the
    /// Castle Siege, even if it lies in front of them, and nothing out of the personal store.
    /// </summary>
    [Test]
    public async Task RegisterAsync_KeepsSignsOfLordAndStoreItemsAsync()
    {
        var player = await CreatePlayerAtArcherAsync().ConfigureAwait(false);
        var sign = CreateRena(40, 3);
        var forSale = CreateRena(5);
        var storeSlot = InventoryConstants.FirstStoreItemSlotIndex;
        await player.Inventory!.AddItemAsync(12, sign).ConfigureAwait(false);
        await player.Inventory!.AddItemAsync(13, CreateRena(2)).ConfigureAwait(false);
        Assert.That(await player.ShopStorage!.AddItemAsync(storeSlot, forSale).ConfigureAwait(false), Is.True);

        await this._action.RegisterAsync(player).ConfigureAwait(false);
        Assert.That(GetTotal(player), Is.EqualTo(2));
        await this._action.RegisterAsync(player).ConfigureAwait(false);

        Assert.That(GetTotal(player), Is.EqualTo(2), "there is no Rena left");
        Assert.That(player.Money, Is.EqualTo(2 * 5_000_000));
        Assert.That(player.Inventory.Items, Is.EquivalentTo(new[] { sign }));
        Assert.That(player.ShopStorage.Items, Is.EquivalentTo(new[] { forSale }));
        Assert.That(sign.Durability, Is.EqualTo(40));
        Assert.That(forSale.Durability, Is.EqualTo(5));
    }

    /// <summary>
    /// Tests that only as many Renas are taken as the zen limit allows, and that the rest stays in the inventory.
    /// </summary>
    [Test]
    public async Task RegisterAsync_NearMoneyLimit_KeepsTheRestAsync()
    {
        var player = await CreatePlayerAtArcherAsync().ConfigureAwait(false);
        player.Money = int.MaxValue - 23_000_000;
        var renas = CreateRena(12);
        await player.Inventory!.AddItemAsync(12, renas).ConfigureAwait(false);

        await this._action.RegisterAsync(player).ConfigureAwait(false);

        Assert.That(player.Money, Is.EqualTo(int.MaxValue - 3_000_000));
        Assert.That(renas.Durability, Is.EqualTo(8));
        Assert.That(player.Inventory.Items, Is.EquivalentTo(new[] { renas }));
        Assert.That(GetTotal(player), Is.EqualTo(4));

        await this._action.RegisterAsync(player).ConfigureAwait(false);
        Assert.That(renas.Durability, Is.EqualTo(8));
        Assert.That(GetTotal(player), Is.EqualTo(4));
    }

    /// <summary>
    /// Tests that nothing is taken and nothing is given, if there is no place for the jewels.
    /// </summary>
    /// <param name="freeSlots">The number of free places.</param>
    [TestCase(0)]
    [TestCase(1)]
    public async Task RegisterAsync_WithoutPlaceForTheJewels_ChangesNothingAsync(int freeSlots)
    {
        var player = await CreatePlayerAtArcherAsync().ConfigureAwait(false);
        var renas = CreateRena(250);
        await player.Inventory!.AddItemAsync(12, renas).ConfigureAwait(false);
        var filler = new ItemDefinition { Group = 14, Number = 0, Width = 1, Height = 1, Durability = 1 };
        while (player.Inventory.FreeSlots.Count() > freeSlots)
        {
            await player.Inventory.AddItemAsync(new Item { Definition = filler, Durability = 1 }).ConfigureAwait(false);
        }

        var items = player.Inventory.Items.ToList();

        // 25 jewels of three kinds need three places; that all of them are of the same kind is as good as impossible.
        await this._action.RegisterAsync(player).ConfigureAwait(false);

        Assert.That(player.Inventory.Items, Is.EquivalentTo(items));
        Assert.That(renas.Durability, Is.EqualTo(250));
        Assert.That(player.Money, Is.Zero);
        Assert.That(GetTotal(player), Is.Zero);
    }

    /// <summary>
    /// Tests that a rule without bonus gives only the zen, and that unknown bonus items are ignored.
    /// </summary>
    /// <param name="itemsPerBonus">The number of items per bonus.</param>
    /// <param name="bonusItem">The bonus item.</param>
    [TestCase(0, "14/13")]
    [TestCase(10, "14/99")]
    [TestCase(10, "Bless")]
    public async Task RegisterAsync_WithoutBonus_GivesOnlyZenAsync(int itemsPerBonus, string bonusItem)
    {
        var player = await CreatePlayerAtArcherAsync(itemsPerBonus, bonusItem).ConfigureAwait(false);
        await player.Inventory!.AddItemAsync(12, CreateRena(30)).ConfigureAwait(false);

        await this._action.RegisterAsync(player).ConfigureAwait(false);

        Assert.That(player.Inventory.Items, Is.Empty);
        Assert.That(player.Money, Is.EqualTo(30 * 5_000_000));
    }

    /// <summary>
    /// Tests what the client gets: the registration window when the dialog opens, but only the new number after a registration.
    /// Another window packet would let the client end the dialog, so that its button wouldn't work a second time.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <param name="expectedPacket">The expected packet.</param>
    [TestCase(ItemRegistrationOperation.OpenRegistrationDialog, "C1-0E-94-00-15-00-00-00-07-00-FF-FF-FF-FF")]
    [TestCase(ItemRegistrationOperation.RegistrationCompleted, "C1-08-95-00-15-00-00-00")]
    public async Task ResultKeepsTheWindowOpenAsync(ItemRegistrationOperation operation, string expectedPacket)
    {
        var source = await CreatePlayerAtArcherAsync().ConfigureAwait(false);
        source.SelectedCharacter!.Attributes.Add(new AttributeSystem.StatAttribute(GameLogic.Attributes.Stats.TotalRegisteredRenas, 21));
        await source.Inventory!.AddItemAsync(12, CreateRena(7)).ConfigureAwait(false);
        await source.Inventory!.AddItemAsync(13, CreateRena(40, 3)).ConfigureAwait(false);
        var context = new Mock<IGameServerContext>();
        context.Setup(c => c.PersistenceContextProvider).Returns(source.GameContext.PersistenceContextProvider);
        context.Setup(c => c.Configuration).Returns(source.GameContext.Configuration);
        context.Setup(c => c.PlugInManager).Returns(source.GameContext.PlugInManager);
        context.Setup(c => c.FeaturePlugIns).Returns(source.GameContext.FeaturePlugIns);
        context.Setup(c => c.LoggerFactory).Returns(source.GameContext.LoggerFactory);
        var (player, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer(context.Object);

        // The remote player gets the character and the inventory, without entering the world.
        foreach (var name in new[] { "_selectedCharacter", "_storages" })
        {
            var field = typeof(Player).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
            field.SetValue(player, field.GetValue(source));
        }

        await new ItemRegistrationResultPlugIn(player).RegistrationResultAsync(236, operation).ConfigureAwait(false);

        Assert.That(BitConverter.ToString(output.ToArray()), Is.EqualTo(expectedPacket));
    }

    /// <summary>
    /// Tests that when the required item threshold is reached, the counter resets and Zen is rewarded.
    /// </summary>
    [Test]
    public async Task RegisterAsync_ReachesThreshold_ResetsCounterAndRewardsZenAsync()
    {
        var player = await CreatePlayerWithPlugInAsync(requiredItemsCount: 5, rewardZen: 2000000).ConfigureAwait(false);
        var npcMock = new Mock<NonPlayerCharacter>(new MonsterSpawnArea(), new MonsterDefinition { Number = 236 }, player.CurrentMap!);
        player.OpenedNpc = npcMock.Object;

        player.GameContext.Configuration.MaximumInventoryMoney = int.MaxValue;

        // Pre-set the registered count to 4 (one away from threshold of 5)
        var registeredStat = new AttributeSystem.StatAttribute(GameLogic.Attributes.Stats.RegisteredRenas, 4);
        var totalStat = new AttributeSystem.StatAttribute(GameLogic.Attributes.Stats.TotalRegisteredRenas, 4);
        player.SelectedCharacter!.Attributes.Add(registeredStat);
        player.SelectedCharacter.Attributes.Add(totalStat);
        if (player.Attributes != null)
        {
            player.Attributes[GameLogic.Attributes.Stats.RegisteredRenas] = 4;
            player.Attributes[GameLogic.Attributes.Stats.TotalRegisteredRenas] = 4;
        }

        var initialMoney = player.Money;

        var renaDefinition = new ItemDefinition
        {
            Group = 14,
            Number = 21,
            Width = 1,
            Height = 1,
        };

        var renaItem = new Item
        {
            Definition = renaDefinition,
            ItemSlot = 15,
        };

        await player.Inventory!.AddItemAsync(15, renaItem).ConfigureAwait(false);

        await this._action.RegisterAsync(player).ConfigureAwait(false);

        var finalRegistered = player.SelectedCharacter.Attributes
            .FirstOrDefault(a => a.Definition == GameLogic.Attributes.Stats.RegisteredRenas);
        var finalTotal = player.SelectedCharacter.Attributes
            .FirstOrDefault(a => a.Definition == GameLogic.Attributes.Stats.TotalRegisteredRenas);

        Assert.That(finalRegistered?.Value ?? 0, Is.EqualTo(0));
        Assert.That(finalTotal?.Value ?? 0, Is.EqualTo(5));
        Assert.That(player.Money, Is.EqualTo(initialMoney + 2000000));
    }

    /// <summary>
    /// Tests that when the Zen reward would exceed the maximum inventory money, the item is not
    /// consumed and the registered counter is not incremented (instead of silently losing both).
    /// </summary>
    [Test]
    public async Task RegisterAsync_MoneyLimitWouldBeExceeded_DoesNotConsumeItemOrLoseRewardAsync()
    {
        var player = await CreatePlayerWithPlugInAsync(rewardZen: 1000).ConfigureAwait(false);
        var npcMock = new Mock<NonPlayerCharacter>(new MonsterSpawnArea(), new MonsterDefinition { Number = 236 }, player.CurrentMap!);
        player.OpenedNpc = npcMock.Object;

        player.GameContext.Configuration.MaximumInventoryMoney = 1000;
        player.Money = 500;

        var renaDefinition = new ItemDefinition
        {
            Group = 14,
            Number = 21,
            Width = 1,
            Height = 1,
        };

        var renaItem = new Item
        {
            Definition = renaDefinition,
            ItemSlot = 20,
        };

        await player.Inventory!.AddItemAsync(20, renaItem).ConfigureAwait(false);

        await this._action.RegisterAsync(player).ConfigureAwait(false);

        var registeredStat = player.SelectedCharacter!.Attributes
            .FirstOrDefault(a => a.Definition == GameLogic.Attributes.Stats.RegisteredRenas);

        Assert.That(registeredStat?.Value ?? 0, Is.EqualTo(0), "Counter should not be incremented when the reward can't fit.");
        Assert.That(player.Inventory.ItemStorage.Items, Does.Contain(renaItem), "Item should not be consumed when the reward can't fit.");
        Assert.That(player.Money, Is.EqualTo(500), "Money should stay unchanged.");
    }

    /// <summary>
    /// Tests that registration does nothing when the ItemRegistrationFeaturePlugIn is not active,
    /// instead of silently falling back to a default configuration.
    /// </summary>
    [Test]
    public async Task RegisterAsync_FeatureNotActive_DoesNothingAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.GameContext.PlugInManager.RegisterPlugIn<IItemRegistrationStrategy, GoldenArcherRegistrationStrategy>();

        var npcMock = new Mock<NonPlayerCharacter>(new MonsterSpawnArea(), new MonsterDefinition { Number = 236 }, player.CurrentMap!);
        player.OpenedNpc = npcMock.Object;

        var renaDefinition = new ItemDefinition
        {
            Group = 14,
            Number = 21,
            Width = 1,
            Height = 1,
        };

        var renaItem = new Item
        {
            Definition = renaDefinition,
            ItemSlot = 25,
        };

        await player.Inventory!.AddItemAsync(25, renaItem).ConfigureAwait(false);

        var success = await this._action.RegisterAsync(player).ConfigureAwait(false);

        Assert.That(success, Is.False, "Registration should not succeed when the feature plug-in is not active.");
        Assert.That(player.Inventory.ItemStorage.Items, Does.Contain(renaItem), "Item should not be consumed when the feature plug-in is not active.");
    }

    /// <summary>
    /// Tests that registration does nothing when the ItemRegistrationFeaturePlugIn is active but its
    /// Configuration is null, instead of silently falling back to a default (Golden Archer) configuration.
    /// </summary>
    [Test]
    public async Task RegisterAsync_FeatureConfigurationIsNull_DoesNothingAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.GameContext.FeaturePlugIns.AddPlugIn(
            new ItemRegistrationFeaturePlugIn { Configuration = null }, true);
        player.GameContext.PlugInManager.RegisterPlugIn<IItemRegistrationStrategy, GoldenArcherRegistrationStrategy>();

        var npcMock = new Mock<NonPlayerCharacter>(new MonsterSpawnArea(), new MonsterDefinition { Number = 236 }, player.CurrentMap!);
        player.OpenedNpc = npcMock.Object;

        var renaDefinition = new ItemDefinition
        {
            Group = 14,
            Number = 21,
            Width = 1,
            Height = 1,
        };

        var renaItem = new Item
        {
            Definition = renaDefinition,
            ItemSlot = 25,
        };

        await player.Inventory!.AddItemAsync(25, renaItem).ConfigureAwait(false);

        var success = await this._action.RegisterAsync(player).ConfigureAwait(false);

        Assert.That(success, Is.False, "Registration should not succeed when the feature's configuration is null.");
        Assert.That(player.Inventory.ItemStorage.Items, Does.Contain(renaItem), "Item should not be consumed when the feature's configuration is null.");
    }

    private static Item CreateRena(byte pieces, byte level = 0) => new()
    {
        Definition = new ItemDefinition { Group = 14, Number = 21, Width = 1, Height = 1, Durability = 255 },
        Level = level,
        Durability = pieces,
    };

    private static int GetJewelCount(Player player)
        => player.Inventory!.Items.Where(i => i.Definition is { Group: 14, Number: 13 or 14 } or { Group: 12, Number: 15 }).Sum(i => (int)i.Durability);

    private static int GetTotal(Player player) => GetStat(player, GameLogic.Attributes.Stats.TotalRegisteredRenas);

    private static int GetProgress(Player player) => GetStat(player, GameLogic.Attributes.Stats.RegisteredRenas);

    private static int GetStat(Player player, AttributeSystem.AttributeDefinition stat)
        => (int)(player.SelectedCharacter!.Attributes.FirstOrDefault(a => a.Definition == stat)?.Value ?? 0);

    /// <summary>
    /// Creates a player who talks to the Golden Archer, with the default rule and the jewels in the configuration.
    /// </summary>
    private static async Task<Player> CreatePlayerAtArcherAsync(int? itemsPerBonus = null, string? bonusItem = null)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var configuration = new ItemRegistrationConfiguration();
        var rule = configuration.Rules.Single();
        rule.ItemsPerBonus = itemsPerBonus ?? rule.ItemsPerBonus;
        rule.BonusItems = bonusItem is null ? rule.BonusItems : [bonusItem];
        foreach (var (group, number) in new (byte, short)[] { (14, 13), (14, 14), (12, 15) })
        {
            player.GameContext.Configuration.Items.Add(new ItemDefinition { Group = group, Number = number, Width = 1, Height = 1, Durability = 1, IsActive = true });
        }

        player.GameContext.Configuration.MaximumInventoryMoney = int.MaxValue;
        player.GameContext.FeaturePlugIns.AddPlugIn(new ItemRegistrationFeaturePlugIn { Configuration = configuration }, true);
        player.GameContext.PlugInManager.RegisterPlugIn<IItemRegistrationStrategy, GoldenArcherRegistrationStrategy>();
        player.OpenedNpc = new Mock<NonPlayerCharacter>(new MonsterSpawnArea(), new MonsterDefinition { Number = 236 }, player.CurrentMap!).Object;
        player.Money = 0;
        return player;
    }

    /// <summary>
    /// Creates a player with the ItemRegistrationFeaturePlugIn already registered.
    /// </summary>
    private static async Task<Player> CreatePlayerWithPlugInAsync(
        short npcNumber = 236,
        byte acceptedItemGroup = 14,
        short acceptedItemNumber = 21,
        int requiredItemsCount = 1,
        int rewardZen = 5000000,
        DropItemGroup? rewardDropItemGroup = null)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);

        var config = new ItemRegistrationConfiguration
        {
            Rules = new List<NpcItemRegistrationRule>
            {
                new NpcItemRegistrationRule
                {
                    NpcNumber = npcNumber,
                    AcceptedItemGroup = acceptedItemGroup,
                    AcceptedItemNumber = acceptedItemNumber,
                    RequiredItemsCount = requiredItemsCount,
                    RewardZen = rewardZen,
                    RewardDropItemGroup = rewardDropItemGroup,
                },
            },
        };

        player.GameContext.FeaturePlugIns.AddPlugIn(
            new ItemRegistrationFeaturePlugIn { Configuration = config }, true);

        player.GameContext.PlugInManager.RegisterPlugIn<IItemRegistrationStrategy, GoldenArcherRegistrationStrategy>();

        return player;
    }
}
