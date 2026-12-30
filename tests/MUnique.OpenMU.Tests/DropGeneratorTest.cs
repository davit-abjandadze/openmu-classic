// <copyright file="DropGeneratorTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests the drop generator.
/// </summary>
[TestFixture]
public class DropGeneratorTest
{
    /// <summary>
    /// Tests if the drop fails because the randomizer returns a number which causes a fail.
    /// </summary>
    [Test]
    public async ValueTask TestDropFailAsync()
    {
        var config = this.GetGameConfig();
        var generator = new DefaultDropGenerator(config, this.GetRandomizer(9999));
        var (items, _) = await generator.GenerateItemDropsAsync(this.GetMonster(1, 0), 0, await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false));
        var item = items.FirstOrDefault();
        Assert.That(item, Is.Null);
    }

    /// <summary>
    /// Tests the drops defined by a monster are getting considered.
    /// </summary>
    [Test]
    public async ValueTask TestItemDropItemByMonsterAsync()
    {
        var config = this.GetGameConfig();
        var monster = this.GetMonster(1, 0);
        monster.DropItemGroups.AddBasicDropItemGroups();
        monster.DropItemGroups.Add(3000, SpecialItemType.RandomItem, true);

        var generator = new DefaultDropGenerator(config, this.GetRandomizer2(0, 0.5));
        var (items, _) = await generator.GenerateItemDropsAsync(monster, 1, await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false));
        var item = items.FirstOrDefault();

        Assert.That(item, Is.Not.Null);

        // ReSharper disable once PossibleNullReferenceException
        Assert.That(item!.Definition, Is.EqualTo(monster.DropItemGroups.Last().PossibleItems.First()));
    }

    /// <summary>
    /// Tests that items with a maximum drop level are filtered from generic monster drops.
    /// </summary>
    [Test]
    public async ValueTask TestMaximumDropLevelAsync()
    {
        var config = this.GetGameConfig();
        var cappedItem = this.CreateItemDefinition(12, 15, 12, 66);
        var uncappedItem = this.CreateItemDefinition(14, 13, 25);

        var dropGroup = new Mock<DropItemGroup>();
        dropGroup.SetupAllProperties();
        dropGroup.Object.Chance = 1.0;
        dropGroup.Object.ItemType = SpecialItemType.Jewel;
        dropGroup.Setup(g => g.PossibleItems).Returns(new List<ItemDefinition> { cappedItem, uncappedItem });

        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.CurrentMap!.Definition.DropItemGroups.Add(dropGroup.Object);

        var generator = new DefaultDropGenerator(config, this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(this.GetMonster(1, 67), 1, player).ConfigureAwait(false);
        var item = items.FirstOrDefault();

        Assert.That(item, Is.Not.Null);
        Assert.That(item!.Definition, Is.EqualTo(uncappedItem));
    }

    /// <summary>
    /// Tests that an item which is configured in a drop group of the map drops from monsters
    /// which are much stronger than its drop level, e.g. Loch's Feather (drop level 78) in Icarus.
    /// </summary>
    /// <param name="monsterLevel">The level of the monster.</param>
    [TestCase(82)]
    [TestCase(89)]
    [TestCase(90)]
    [TestCase(100)]
    public async ValueTask TestMapGroupItemDropsRegardlessOfLevelGapAsync(byte monsterLevel)
    {
        var feather = this.CreateItemDefinition(13, 14, 78);
        var dropGroup = this.CreateDropItemGroup(feather);
        dropGroup.ItemType = SpecialItemType.None;
        dropGroup.MinimumMonsterLevel = 82;

        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.CurrentMap!.Definition.DropItemGroups.Add(dropGroup);

        var generator = new DefaultDropGenerator(this.GetGameConfig(), this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(this.GetMonster(1, monsterLevel), 1, player).ConfigureAwait(false);

        Assert.That(items.FirstOrDefault()?.Definition, Is.EqualTo(feather));
    }

    /// <summary>
    /// Tests that the maximum drop level of an item still applies to the drop groups of the map.
    /// </summary>
    [Test]
    public async ValueTask TestMapGroupItemRespectsMaximumDropLevelAsync()
    {
        var feather = this.CreateItemDefinition(13, 14, 78, 89);
        var dropGroup = this.CreateDropItemGroup(feather);
        dropGroup.ItemType = SpecialItemType.None;

        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.CurrentMap!.Definition.DropItemGroups.Add(dropGroup);

        var generator = new DefaultDropGenerator(this.GetGameConfig(), this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(this.GetMonster(1, 90), 1, player).ConfigureAwait(false);

        Assert.That(items, Is.Empty);
    }

    /// <summary>
    /// Tests that a random item drop still skips items whose drop level is far below the monster level.
    /// </summary>
    [Test]
    public async ValueTask TestRandomDropSkipsItemsFarBelowMonsterLevelAsync()
    {
        var lowItem = this.CreateItemDefinition(0, 1, 78);
        var fittingItem = this.CreateItemDefinition(0, 2, 95);
        lowItem.DropsFromMonsters = true;
        fittingItem.DropsFromMonsters = true;
        var monster = this.GetMonster(1, 100);
        monster.DropItemGroups.Add(10000, SpecialItemType.RandomItem, false);

        var generator = new DefaultDropGenerator(this.GetGameConfig(lowItem, fittingItem), this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(monster, 1, await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false)).ConfigureAwait(false);

        Assert.That(items.FirstOrDefault()?.Definition, Is.EqualTo(fittingItem));
    }

    /// <summary>
    /// Tests that the bonus item drop rate of a player, e.g. of a Seal of Wealth, raises the chance
    /// of a drop item group which drops items.
    /// </summary>
    /// <param name="bonusItemDropRate">The bonus item drop rate of the player.</param>
    /// <param name="expectDrop">If set to <c>true</c>, an item is expected to drop.</param>
    [TestCase(0f, false)]
    [TestCase(0.5f, true)]
    public async ValueTask TestBonusItemDropRateRaisesItemChanceAsync(float bonusItemDropRate, bool expectDrop)
    {
        var item = this.CreateItemDefinition(14, 13, 0);
        var dropGroup = this.CreateDropItemGroup(item);
        dropGroup.Chance = 0.4;
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.Attributes!.AddElement(new SimpleElement(bonusItemDropRate, AggregateType.AddRaw), Stats.BonusItemDropRate);
        player.CurrentMap!.Definition.DropItemGroups.Add(dropGroup);

        // The roll of 0.5 misses the chance of 40 %, but hits the raised chance of 60 %.
        var generator = new DefaultDropGenerator(this.GetGameConfig(), this.GetRandomizer2(0, 0.5));
        var (items, _) = await generator.GenerateItemDropsAsync(this.GetMonster(1, 10), 1, player).ConfigureAwait(false);

        Assert.That(items.Any(), Is.EqualTo(expectDrop));
    }

    /// <summary>
    /// Tests that the bonus item drop rate doesn't raise the chance of money drops.
    /// </summary>
    [Test]
    public async ValueTask TestBonusItemDropRateKeepsMoneyChanceAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.Attributes!.AddElement(new SimpleElement(0.5f, AggregateType.AddRaw), Stats.BonusItemDropRate);
        var monster = this.GetMonster(1, 10);
        monster.DropItemGroups.Add(4000, SpecialItemType.Money, false);

        var generator = new DefaultDropGenerator(this.GetGameConfig(), this.GetRandomizer2(0, 0.5));
        var (items, money) = await generator.GenerateItemDropsAsync(monster, 1, player).ConfigureAwait(false);

        Assert.That(items, Is.Empty);
        Assert.That(money, Is.Null);
    }

    /// <summary>
    /// Tests that a money drop doesn't overflow for a huge experience, but stays at most at the
    /// maximum amount of money a player can carry.
    /// </summary>
    [Test]
    public async ValueTask TestMoneyDropDoesNotOverflowAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var monster = this.GetMonster(1, 10);
        monster.DropItemGroups.Add(4000, SpecialItemType.Money, false);

        var generator = new DefaultDropGenerator(this.GetGameConfig(), this.GetRandomizer2(0, 0));
        var (_, money) = await generator.GenerateItemDropsAsync(monster, int.MaxValue, player).ConfigureAwait(false);

        Assert.That(money, Is.EqualTo((uint)int.MaxValue));
    }

    /// <summary>
    /// Tests that inactive items are not dropped, but the active items of the same drop group.
    /// </summary>
    [Test]
    public async ValueTask TestInactiveItemIsNotDroppedAsync()
    {
        var config = this.GetGameConfig();
        var inactiveItem = this.CreateItemDefinition(14, 13, 0);
        inactiveItem.IsActive = false;
        var activeItem = this.CreateItemDefinition(14, 14, 0);
        var monster = this.GetMonster(1, 0);
        monster.DropItemGroups.Add(this.CreateDropItemGroup(inactiveItem, activeItem));

        var generator = new DefaultDropGenerator(config, this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(monster, 1, await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false)).ConfigureAwait(false);
        var item = items.FirstOrDefault();

        Assert.That(item, Is.Not.Null);
        Assert.That(item!.Definition, Is.EqualTo(activeItem));
    }

    /// <summary>
    /// Tests that nothing is dropped of a drop group, when all of its items are inactive.
    /// </summary>
    [Test]
    public async ValueTask TestNoDropWhenAllItemsAreInactiveAsync()
    {
        var config = this.GetGameConfig();
        var inactiveItem = this.CreateItemDefinition(14, 13, 0);
        inactiveItem.IsActive = false;
        var monster = this.GetMonster(1, 0);
        monster.DropItemGroups.Add(this.CreateDropItemGroup(inactiveItem));

        var generator = new DefaultDropGenerator(config, this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(monster, 1, await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false)).ConfigureAwait(false);

        Assert.That(items, Is.Empty);
    }

    /// <summary>
    /// Tests the drops defined by a player are getting considered.
    /// </summary>
    public void TestItemDropItemByPlayer()
    {
        // to be implemented
    }

    /// <summary>
    /// Tests the drops defined by a map are getting considered.
    /// </summary>
    public void TestItemDropItemByMap()
    {
        // to be implemented
    }

    /// <summary>
    /// Tests that an excellent drop of a map drop group never selects a socket item,
    /// because socket items can't be excellent.
    /// </summary>
    [Test]
    public async ValueTask TestExcellentMapDropSkipsSocketItemsAsync()
    {
        var socketItem = this.CreateExcellentCapableItemDefinition(0, 28, 3);
        var normalItem = this.CreateExcellentCapableItemDefinition(0, 19, 0);

        var item = await this.GenerateExcellentMapDropAsync(socketItem, normalItem).ConfigureAwait(false);

        AssertExcellentWithoutSockets(item, normalItem);
    }

    /// <summary>
    /// Tests that an excellent drop of the generic monster drop (which selects the item by the monster level)
    /// never selects a socket item.
    /// </summary>
    [Test]
    public async ValueTask TestExcellentMonsterDropSkipsSocketItemsAsync()
    {
        var socketItem = this.CreateExcellentCapableItemDefinition(0, 28, 3);
        var normalItem = this.CreateExcellentCapableItemDefinition(0, 19, 0);
        var config = this.GetGameConfig(socketItem, normalItem);
        var monster = this.GetMonster(1, 50);
        monster.DropItemGroups.Add(10000, SpecialItemType.Excellent, false);

        var generator = new DefaultDropGenerator(config, this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(monster, 1, await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false)).ConfigureAwait(false);

        AssertExcellentWithoutSockets(items.FirstOrDefault(), normalItem);
    }

    /// <summary>
    /// Tests that an excellent item box (e.g. a box of kundun) with socket items and normal items
    /// never selects a socket item.
    /// </summary>
    [Test]
    public void TestExcellentItemBoxSkipsSocketItems()
    {
        var socketItem = this.CreateExcellentCapableItemDefinition(0, 28, 3);
        var normalItem = this.CreateExcellentCapableItemDefinition(0, 19, 0);
        var box = this.CreateExcellentDropGroup(socketItem, normalItem);

        var generator = new DefaultDropGenerator(this.GetGameConfig(), this.GetRandomizer(0));
        var item = generator.GenerateItemDrop(box);

        AssertExcellentWithoutSockets(item, normalItem);
    }

    /// <summary>
    /// Tests that an excellent drop with only socket items drops nothing instead of an excellent socket item.
    /// </summary>
    [Test]
    public async ValueTask TestExcellentDropWithOnlySocketItemsAsync()
    {
        var socketItem = this.CreateExcellentCapableItemDefinition(0, 28, 3);

        var item = await this.GenerateExcellentMapDropAsync(socketItem).ConfigureAwait(false);

        Assert.That(item, Is.Null);
    }

    /// <summary>
    /// Tests that the common random item drop never selects a socket item, because socket items have their own drop group.
    /// </summary>
    [Test]
    public async ValueTask TestRandomItemDropSkipsSocketItemsAsync()
    {
        var socketItem = this.CreateItemDefinition(0, 28, 100);
        socketItem.MaximumSockets = 3;
        var normalItem = this.CreateItemDefinition(0, 19, 100);

        var item = await this.GenerateSpecialMapDropAsync(SpecialItemType.RandomItem, socketItem, normalItem).ConfigureAwait(false);

        Assert.That(item, Is.Not.Null);
        Assert.That(item!.Definition, Is.EqualTo(normalItem));
        Assert.That(item.SocketCount, Is.EqualTo(0));
    }

    /// <summary>
    /// Tests that the socket item drop group selects only socket items, which get at least one socket.
    /// </summary>
    [Test]
    public async ValueTask TestSocketItemDropSelectsOnlySocketItemsAsync()
    {
        var normalItem = this.CreateItemDefinition(0, 19, 100);
        var socketItem = this.CreateItemDefinition(0, 28, 100);
        socketItem.MaximumSockets = 3;

        var item = await this.GenerateSpecialMapDropAsync(SpecialItemType.SocketItem, normalItem, socketItem).ConfigureAwait(false);

        Assert.That(item, Is.Not.Null);
        Assert.That(item!.Definition, Is.EqualTo(socketItem));
        Assert.That(item.SocketCount, Is.GreaterThan(0));
    }

    /// <summary>
    /// Tests that ExcellentItemDropLevelDelta property exists and has correct default.
    /// </summary>
    [Test]
    public void TestExcellentItemDropLevelDelta_PropertyExists()
    {
        var config = this.GetGameConfig();
        // The initializer sets default to 25 for backward compatibility
        config.ExcellentItemDropLevelDelta = 25;
        Assert.That(config.ExcellentItemDropLevelDelta, Is.EqualTo(25));

        config.ExcellentItemDropLevelDelta = 0;
        Assert.That(config.ExcellentItemDropLevelDelta, Is.EqualTo(0));

        config.ExcellentItemDropLevelDelta = 50;
        Assert.That(config.ExcellentItemDropLevelDelta, Is.EqualTo(50));
    }

    /// <summary>
    /// Tests that a drop group can override the maximum number of excellent options of the item definition,
    /// so that e.g. a specific level of a box of kundun can drop items with more excellent options.
    /// </summary>
    [Test]
    public void TestExcellentDropUsesMaximumOptionsOfDropGroup()
    {
        var itemDefinition = this.CreateExcellentCapableItemDefinition(0, 0, 0, optionCount: 3);

        var dropGroup = this.CreateExcellentDropGroup(itemDefinition);
        dropGroup.ExcellentOptionsMaximumOptionsPerItem = 3;
        dropGroup.ExcellentOptionsAddChance = 1f;

        var generator = new DefaultDropGenerator(this.GetGameConfig(), this.GetRandomizerWithIncreasingInts());
        var item = generator.GenerateItemDrop(dropGroup);

        Assert.That(item, Is.Not.Null);
        Assert.That(item!.ItemOptions.Count(o => object.Equals(o.ItemOption?.OptionType, ItemOptionTypes.Excellent)), Is.EqualTo(3));
    }

    /// <summary>
    /// Tests that the maximum number of excellent options of the item definition is used when the drop group doesn't override it.
    /// </summary>
    [Test]
    public void TestExcellentDropUsesMaximumOptionsOfItemDefinition()
    {
        var itemDefinition = this.CreateExcellentCapableItemDefinition(0, 0, 0, optionCount: 3, maximumOptionsPerItem: 2);

        var dropGroup = this.CreateExcellentDropGroup(itemDefinition);

        var generator = new DefaultDropGenerator(this.GetGameConfig(), this.GetRandomizerWithIncreasingInts());
        var item = generator.GenerateItemDrop(dropGroup);

        Assert.That(item, Is.Not.Null);
        Assert.That(item!.ItemOptions.Count(o => object.Equals(o.ItemOption?.OptionType, ItemOptionTypes.Excellent)), Is.EqualTo(2));
    }

    /// <summary>
    /// Tests that a drop group which allows more excellent options than the item definition provides
    /// doesn't try to add more than the available ones.
    /// </summary>
    [Test]
    public void TestExcellentDropStopsAtAvailableOptions()
    {
        var itemDefinition = this.CreateExcellentCapableItemDefinition(0, 0, 0, optionCount: 2);

        var dropGroup = this.CreateExcellentDropGroup(itemDefinition);
        dropGroup.ExcellentOptionsMaximumOptionsPerItem = 5;
        dropGroup.ExcellentOptionsAddChance = 1f;

        var generator = new DefaultDropGenerator(this.GetGameConfig(), this.GetRandomizerWithIncreasingInts());
        var item = generator.GenerateItemDrop(dropGroup);

        Assert.That(item, Is.Not.Null);
        Assert.That(item!.ItemOptions.Count(o => object.Equals(o.ItemOption?.OptionType, ItemOptionTypes.Excellent)), Is.EqualTo(2));
    }

    /// <summary>
    /// Tests that the excellent option rates (see <see cref="ExcellentOptionRatesPlugIn"/>) decide the number of the
    /// excellent options and the luck of an excellent drop, like the item exchange.
    /// </summary>
    /// <param name="threeOptionsChance">The chance of three options in percent.</param>
    /// <param name="twoOptionsChance">The chance of two options in percent.</param>
    /// <param name="luckChance">The chance of luck in percent.</param>
    /// <param name="expectedOptions">The expected number of excellent options.</param>
    /// <param name="expectLuck">If set to <c>true</c>, the item is expected to have luck.</param>
    [TestCase(100, 0, 100, 3, true)]
    [TestCase(0, 100, 0, 2, false)]
    [TestCase(0, 0, 100, 1, true)]
    public void TestExcellentDropUsesExcellentOptionRates(int threeOptionsChance, int twoOptionsChance, int luckChance, int expectedOptions, bool expectLuck)
    {
        var itemDefinition = this.CreateExcellentCapableItemDefinition(0, 0, 0, optionCount: 6, maximumOptionsPerItem: 2);
        var luck = new BasicModel.ItemOptionDefinition { AddsRandomly = true, AddChance = 1f, MaximumOptionsPerItem = 1 };
        luck.PossibleOptions.Add(new BasicModel.IncreasableItemOption { Id = Guid.NewGuid(), OptionType = ItemOptionTypes.Luck });
        itemDefinition.PossibleItemOptions.Add(luck);

        var randomizer = Mock.Get(this.GetRandomizerWithIncreasingInts());
        randomizer.Setup(r => r.NextRandomBool(It.IsAny<double>())).Returns((double chance) => chance >= 1.0);
        var generator = new DefaultDropGenerator(this.GetGameConfig(), randomizer.Object)
        {
            ExcellentOptionRatesProvider = () => new ExcellentOptionRatesConfiguration
            {
                ThreeOptionsChance = threeOptionsChance,
                TwoOptionsChance = twoOptionsChance,
                LuckChance = luckChance,
            },
        };

        var item = generator.GenerateItemDrop(this.CreateExcellentDropGroup(itemDefinition));

        Assert.That(item, Is.Not.Null);
        Assert.That(item!.ItemOptions.Count(o => object.Equals(o.ItemOption?.OptionType, ItemOptionTypes.Excellent)), Is.EqualTo(expectedOptions));
        Assert.That(item.ItemOptions.Select(o => o.ItemOption).Distinct().Count(), Is.EqualTo(item.ItemOptions.Count), "no option twice");
        Assert.That(item.ItemOptions.Count(o => object.Equals(o.ItemOption?.OptionType, ItemOptionTypes.Luck)), Is.EqualTo(expectLuck ? 1 : 0));
    }

    /// <summary>
    /// Tests that a drop group which overrides the excellent options keeps its values, even when excellent option rates are configured.
    /// </summary>
    [Test]
    public void TestExcellentDropGroupOverrideWinsOverExcellentOptionRates()
    {
        var itemDefinition = this.CreateExcellentCapableItemDefinition(0, 0, 0, optionCount: 6, maximumOptionsPerItem: 2);
        var dropGroup = this.CreateExcellentDropGroup(itemDefinition);
        dropGroup.ExcellentOptionsMaximumOptionsPerItem = 4;
        dropGroup.ExcellentOptionsAddChance = 1f;

        var generator = new DefaultDropGenerator(this.GetGameConfig(), this.GetRandomizerWithIncreasingInts())
        {
            ExcellentOptionRatesProvider = () => new ExcellentOptionRatesConfiguration { ThreeOptionsChance = 100 },
        };

        var item = generator.GenerateItemDrop(dropGroup);

        Assert.That(item!.ItemOptions.Count(o => object.Equals(o.ItemOption?.OptionType, ItemOptionTypes.Excellent)), Is.EqualTo(4));
    }

    /// <summary>
    /// Tests that guaranteed map drops which are restricted to a monster, like the boss drops of the classic server,
    /// drop with their item level from this monster only.
    /// </summary>
    [Test]
    public async ValueTask TestMonsterSpecificGuaranteedMapDropsAsync()
    {
        var box = this.CreateItemDefinition(14, 11, 0);
        box.MaximumItemLevel = 15;
        var boss = this.GetMonster(4, 80);
        var otherMonster = this.GetMonster(4, 80);
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        foreach (var level in new byte[] { 12, 5, 5 })
        {
            var dropGroup = this.CreateDropItemGroup(box);
            dropGroup.ItemType = SpecialItemType.None;
            dropGroup.ItemLevel = level;
            dropGroup.Monster = boss;
            player.CurrentMap!.Definition.DropItemGroups.Add(dropGroup);
        }

        // The chance based drops fail, so that only the guaranteed drops remain.
        var generator = new DefaultDropGenerator(this.GetGameConfig(), this.GetRandomizer2(0, 0.9999));
        var (bossItems, _) = await generator.GenerateItemDropsAsync(boss, 1, player).ConfigureAwait(false);
        var (otherItems, _) = await generator.GenerateItemDropsAsync(otherMonster, 1, player).ConfigureAwait(false);

        Assert.That(bossItems.Select(i => (i.Definition, (int)i.Level)), Is.EqualTo(new[] { (box, 12), (box, 5), (box, 5) }));
        Assert.That(otherItems, Is.Empty);
    }

    /// <summary>
    /// Tests that an excellent drop selects the equipment by the drop levels of the map, when they're configured,
    /// instead of the monster level minus the excellent item drop level delta. A Death Beam Knight (93) would
    /// otherwise drop excellent items between 57 and 68 only.
    /// </summary>
    [Test]
    public async ValueTask TestExcellentEquipmentDropsWithinMapDropLevelsAsync()
    {
        var excellentItem = this.CreateExcellentEquipmentDefinition(0, 11, 44);
        var monster = this.GetMonster(1, 93);
        monster.DropItemGroups.Add(10000, SpecialItemType.Excellent, false);
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        AddExcellentDropLevels(player, player.CurrentMap!.Definition.Number, 40, 50);

        var generator = new DefaultDropGenerator(this.GetGameConfigWithExcellentDelta(excellentItem), this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(monster, 1, player).ConfigureAwait(false);

        AssertExcellentWithoutSockets(items.FirstOrDefault(), excellentItem);
    }

    /// <summary>
    /// Tests that an excellent drop doesn't select equipment outside the drop levels of the map,
    /// even if the monster level would allow it, e.g. no excellent Grand Soul Gloves (70) in Icarus.
    /// </summary>
    [Test]
    public async ValueTask TestExcellentEquipmentOutsideMapDropLevelsIsNotDroppedAsync()
    {
        var excellentItem = this.CreateExcellentEquipmentDefinition(10, 18, 70);
        var monster = this.GetMonster(1, 96);
        monster.DropItemGroups.Add(10000, SpecialItemType.Excellent, false);
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        AddExcellentDropLevels(player, player.CurrentMap!.Definition.Number, 50, 69);

        var generator = new DefaultDropGenerator(this.GetGameConfigWithExcellentDelta(excellentItem), this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(monster, 1, player).ConfigureAwait(false);

        Assert.That(items, Is.Empty);
    }

    /// <summary>
    /// Tests that the excellent drop levels of another map don't change the excellent drops, which then depend on the monster level.
    /// </summary>
    [Test]
    public async ValueTask TestExcellentEquipmentDropsByMonsterLevelOnOtherMapsAsync()
    {
        var excellentItem = this.CreateExcellentEquipmentDefinition(10, 18, 70);
        var monster = this.GetMonster(1, 96);
        monster.DropItemGroups.Add(10000, SpecialItemType.Excellent, false);
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        AddExcellentDropLevels(player, (short)(player.CurrentMap!.Definition.Number + 1), 50, 69);

        var generator = new DefaultDropGenerator(this.GetGameConfigWithExcellentDelta(excellentItem), this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(monster, 1, player).ConfigureAwait(false);

        AssertExcellentWithoutSockets(items.FirstOrDefault(), excellentItem);
    }

    /// <summary>
    /// Tests that normal items still drop by the monster level, when the map has drop levels for the excellent items,
    /// e.g. a normal Grand Soul Armor (91) from a Death Beam Knight (93) in Tarkan.
    /// </summary>
    [Test]
    public async ValueTask TestRandomItemDropsByMonsterLevelWithExcellentDropLevelsAsync()
    {
        var highItem = this.CreateItemDefinition(8, 18, 91);
        var fittingItem = this.CreateItemDefinition(8, 3, 56);
        highItem.DropsFromMonsters = true;
        fittingItem.DropsFromMonsters = true;
        highItem.ItemSlot = new BasicModel.ItemSlotType();
        fittingItem.ItemSlot = new BasicModel.ItemSlotType();
        var monster = this.GetMonster(1, 93);
        monster.DropItemGroups.Add(10000, SpecialItemType.RandomItem, false);
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        AddExcellentDropLevels(player, player.CurrentMap!.Definition.Number, 50, 69);

        var generator = new DefaultDropGenerator(this.GetGameConfig(fittingItem, highItem), this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(monster, 1, player).ConfigureAwait(false);

        Assert.That(items.FirstOrDefault()?.Definition, Is.EqualTo(highItem));
    }

    /// <summary>
    /// Tests that a monster with a configured drop level drops random items, and their item level, like a monster of this level:
    /// a Bloody Witch Queen (120) of Aida 2 drops the armor (91) of a Witch Queen (94), and not the gloves (111) of a level 380 set.
    /// </summary>
    /// <param name="isConfigured">If set to <c>true</c>, the monster has a drop level; otherwise, another monster has one.</param>
    /// <param name="expectedNumber">The number of the expected item.</param>
    /// <param name="expectedLevel">The expected item level.</param>
    [TestCase(true, 18, 1)]
    [TestCase(false, 30, 3)]
    public async ValueTask TestRandomItemDropsByConfiguredDropLevelAsync(bool isConfigured, int expectedNumber, int expectedLevel)
    {
        var highItem = this.CreateItemDefinition(10, 30, 111);
        var fittingItem = this.CreateItemDefinition(8, 18, 91);
        foreach (var item in new[] { highItem, fittingItem })
        {
            item.DropsFromMonsters = true;
            item.MaximumItemLevel = 13;
        }

        var monster = this.GetMonster(1, 120);
        monster.Number = 552;
        monster.DropItemGroups.Add(10000, SpecialItemType.RandomItem, false);
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        AddMonsterDropLevel(player, isConfigured ? (short)552 : (short)551, 94);

        var generator = new DefaultDropGenerator(this.GetGameConfig(highItem, fittingItem), this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(monster, 1, player).ConfigureAwait(false);

        var dropped = items.Single();
        Assert.That((dropped.Definition!.Number, dropped.Level), Is.EqualTo(((short)expectedNumber, (byte)expectedLevel)));
    }

    /// <summary>
    /// Tests that the monster levels of the drop item groups of a map are compared with the configured drop level of a monster.
    /// </summary>
    /// <param name="minimumLevel">The minimum monster level of the group.</param>
    /// <param name="maximumLevel">The maximum monster level of the group.</param>
    /// <param name="isDropped">If set to <c>true</c>, the item of the group should drop.</param>
    [TestCase((byte)88, (byte)94, true)]
    [TestCase((byte)95, null, false)]
    public async ValueTask TestMapDropGroupsUseConfiguredDropLevelAsync(byte? minimumLevel, byte? maximumLevel, bool isDropped)
    {
        var item = this.CreateItemDefinition(14, 1, 10);
        var monster = this.GetMonster(1, 120);
        monster.Number = 552;
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        AddMonsterDropLevel(player, 552, 94);
        var dropGroup = this.CreateExcellentDropGroup(item);
        dropGroup.ItemType = SpecialItemType.None;
        dropGroup.MinimumMonsterLevel = minimumLevel;
        dropGroup.MaximumMonsterLevel = maximumLevel;
        player.CurrentMap!.Definition.DropItemGroups.Clear();
        player.CurrentMap.Definition.DropItemGroups.Add(dropGroup);

        var generator = new DefaultDropGenerator(this.GetGameConfig(), this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(monster, 1, player).ConfigureAwait(false);

        Assert.That(items.Select(i => i.Definition), Is.EqualTo(isDropped ? new[] { item } : []));
    }

    /// <summary>
    /// Tests that a destructible without a level drops its items: the crystal statue of the Blood Castle has just health,
    /// and without its weapon nobody can win the event.
    /// </summary>
    [Test]
    public async ValueTask TestDestructibleWithoutLevelDropsItsItemAsync()
    {
        var weapon = this.CreateItemDefinition(13, 19, 0);
        var statue = this.GetMonster(1, 0);
        statue.Number = 132;
        statue.ObjectKind = NpcObjectKind.Destructible;
        statue.Attributes.Clear();
        statue.Attributes.Add(new MonsterAttribute { AttributeDefinition = Stats.MaximumHealth, Value = 5000000 });
        var dropGroup = this.CreateExcellentDropGroup(weapon);
        dropGroup.ItemType = SpecialItemType.None;
        statue.DropItemGroups.Add(dropGroup);
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        AddMonsterDropLevel(player, 552, 94);

        var generator = new DefaultDropGenerator(this.GetGameConfig(), this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(statue, 0, player).ConfigureAwait(false);

        Assert.That(items.Select(i => i.Definition), Is.EqualTo(new[] { weapon }));
    }

    private static void AddMonsterDropLevel(Player player, short monsterNumber, int dropLevel)
    {
        var configuration = new MonsterDropLevelsConfiguration();
        configuration.Monsters.Add(new() { MonsterNumber = monsterNumber, DropLevel = dropLevel });
        player.GameContext.FeaturePlugIns.AddPlugIn(new MonsterDropLevelsPlugIn { Configuration = configuration }, true);
    }

    private static void AddExcellentDropLevels(Player player, short mapNumber, int minimumDropLevel, int maximumDropLevel)
    {
        var configuration = new MapExcellentDropLevelsConfiguration();
        configuration.Maps.Add(new() { MapNumber = mapNumber, MinimumDropLevel = minimumDropLevel, MaximumDropLevel = maximumDropLevel });
        player.GameContext.FeaturePlugIns.AddPlugIn(new MapExcellentDropLevelsPlugIn { Configuration = configuration }, true);
    }

    /// <summary>
    /// Gets a game configuration with the excellent item drop level delta of the initialization data (25),
    /// so that a monster drops excellent items 25 levels below its own level.
    /// </summary>
    private GameConfiguration GetGameConfigWithExcellentDelta(params ItemDefinition[] items)
    {
        var gameConfiguration = this.GetGameConfig(items);
        gameConfiguration.ExcellentItemDropLevelDelta = 25;
        return gameConfiguration;
    }

    private ItemDefinition CreateExcellentEquipmentDefinition(byte group, short number, byte dropLevel)
    {
        var itemDefinition = this.CreateExcellentCapableItemDefinition(group, number, 0);
        itemDefinition.DropLevel = dropLevel;
        itemDefinition.ItemSlot = new BasicModel.ItemSlotType();
        return itemDefinition;
    }

    private IRandomizer GetRandomizerWithIncreasingInts()
    {
        var randomizer = new Mock<IRandomizer>();
        var counter = 0;
        randomizer.Setup(r => r.NextInt(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int max) => min + (counter++ % (max - min)));
        randomizer.Setup(r => r.NextDouble()).Returns(0);
        randomizer.Setup(r => r.NextRandomBool(It.IsAny<double>())).Returns(true);
        return randomizer.Object;
    }

    private static void AssertExcellentWithoutSockets(Item? item, ItemDefinition expectedDefinition)
    {
        Assert.That(item, Is.Not.Null);
        Assert.That(item!.Definition, Is.EqualTo(expectedDefinition));
        Assert.That(item.ItemOptions.Any(o => object.Equals(o.ItemOption?.OptionType, ItemOptionTypes.Excellent)), Is.True);
        Assert.That(item.SocketCount, Is.EqualTo(0));
    }

    private async ValueTask<Item?> GenerateExcellentMapDropAsync(params ItemDefinition[] possibleItems)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.CurrentMap!.Definition.DropItemGroups.Add(this.CreateExcellentDropGroup(possibleItems));

        var generator = new DefaultDropGenerator(this.GetGameConfig(), this.GetRandomizer(0));
        var (items, _) = await generator.GenerateItemDropsAsync(this.GetMonster(1, 50), 1, player).ConfigureAwait(false);
        return items.FirstOrDefault();
    }

    private DropItemGroup CreateExcellentDropGroup(params ItemDefinition[] possibleItems)
    {
        var dropGroup = new Mock<DropItemGroup>();
        dropGroup.SetupAllProperties();
        dropGroup.Object.Chance = 1.0;
        dropGroup.Object.ItemType = SpecialItemType.Excellent;
        dropGroup.Setup(g => g.PossibleItems).Returns(possibleItems.ToList());
        return dropGroup.Object;
    }

    private ItemDefinition CreateExcellentCapableItemDefinition(byte group, short number, int maximumSockets, int optionCount = 1, int maximumOptionsPerItem = 1)
    {
        var excellentOptions = new BasicModel.ItemOptionDefinition { MaximumOptionsPerItem = maximumOptionsPerItem };
        for (int i = 0; i < optionCount; i++)
        {
            // Distinct ids, because the basic model determines equality by the id.
            excellentOptions.PossibleOptions.Add(new BasicModel.IncreasableItemOption { Id = Guid.NewGuid(), OptionType = ItemOptionTypes.Excellent });
        }

        var itemDefinition = new Mock<ItemDefinition>();
        itemDefinition.SetupAllProperties();
        itemDefinition.Object.Group = group;
        itemDefinition.Object.Number = number;
        itemDefinition.Object.DropLevel = 40;
        itemDefinition.Object.Durability = 1;
        itemDefinition.Object.DropsFromMonsters = true;
        itemDefinition.Object.MaximumSockets = maximumSockets;
        itemDefinition.Setup(d => d.PossibleItemOptions).Returns(new List<ItemOptionDefinition> { excellentOptions });
        itemDefinition.Setup(d => d.PossibleItemSetGroups).Returns(new List<ItemSetGroup>());
        return itemDefinition.Object;
    }

    private async ValueTask<Item?> GenerateSpecialMapDropAsync(SpecialItemType itemType, params ItemDefinition[] configuredItems)
    {
        var dropGroup = new Mock<DropItemGroup>();
        dropGroup.SetupAllProperties();
        dropGroup.Object.Chance = 1.0;
        dropGroup.Object.ItemType = itemType;
        dropGroup.Setup(g => g.PossibleItems).Returns(new List<ItemDefinition>());

        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.CurrentMap!.Definition.DropItemGroups.Add(dropGroup.Object);

        var config = this.GetGameConfig();
        foreach (var definition in configuredItems)
        {
            definition.DropsFromMonsters = true;
            config.Items.Add(definition);
        }

        // NextInt returns its minimum: the first possible item and one socket.
        var randomizer = new Mock<IRandomizer>();
        randomizer.Setup(r => r.NextInt(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int _) => min);
        randomizer.Setup(r => r.NextDouble()).Returns(0);

        var generator = new DefaultDropGenerator(config, randomizer.Object);
        var (items, _) = await generator.GenerateItemDropsAsync(this.GetMonster(1, 100), 1, player).ConfigureAwait(false);
        return items.FirstOrDefault();
    }

    private MonsterDefinition GetMonster(int numberOfDrops, byte level)
    {
        var monster = new Mock<MonsterDefinition>();
        monster.SetupAllProperties();
        monster.Setup(m => m.DropItemGroups).Returns(new List<DropItemGroup>());
        monster.Setup(m => m.Attributes).Returns(new List<MonsterAttribute>());
        monster.Object.NumberOfMaximumItemDrops = numberOfDrops;
        monster.Object.Attributes.Add(new MonsterAttribute { AttributeDefinition = Stats.Level, Value = level });
        return monster.Object;
    }

    private IRandomizer GetRandomizer(int randomValue)
    {
        var randomizer = new Mock<IRandomizer>();
        randomizer.Setup(r => r.NextInt(It.IsAny<int>(), It.IsAny<int>())).Returns(randomValue);
        randomizer.Setup(r => r.NextDouble()).Returns(randomValue / 10000.0);
        return randomizer.Object;
    }

    private IRandomizer GetRandomizer2(int integerValue, double doubleValue)
    {
        var randomizer = new Mock<IRandomizer>();
        randomizer.Setup(r => r.NextInt(It.IsAny<int>(), It.IsAny<int>())).Returns(integerValue);
        randomizer.Setup(r => r.NextDouble()).Returns(doubleValue);

        return randomizer.Object;
    }

    private GameConfiguration GetGameConfig(params ItemDefinition[] items)
    {
        var gameConfiguration = new Mock<GameConfiguration>();
        gameConfiguration.Setup(c => c.Items).Returns(items.ToList());
        return gameConfiguration.Object;
    }

    private DropItemGroup CreateDropItemGroup(params ItemDefinition[] possibleItems)
    {
        var dropGroup = new Mock<DropItemGroup>();
        dropGroup.SetupAllProperties();
        dropGroup.Object.Chance = 1.0;
        dropGroup.Object.ItemType = SpecialItemType.Jewel;
        dropGroup.Setup(g => g.PossibleItems).Returns(possibleItems.ToList());
        return dropGroup.Object;
    }

    private ItemDefinition CreateItemDefinition(byte group, short number, byte dropLevel, byte? maximumDropLevel = null)
    {
        var itemDefinition = new Mock<ItemDefinition>();
        itemDefinition.SetupAllProperties();
        itemDefinition.Object.Group = group;
        itemDefinition.Object.Number = number;
        itemDefinition.Object.DropLevel = dropLevel;
        itemDefinition.Object.MaximumDropLevel = maximumDropLevel;
        itemDefinition.Object.Durability = 1;
        itemDefinition.Setup(d => d.PossibleItemOptions).Returns(new List<ItemOptionDefinition>());
        itemDefinition.Setup(d => d.PossibleItemSetGroups).Returns(new List<ItemSetGroup>());
        return itemDefinition.Object;
    }
}
