// <copyright file="DefaultDropGenerator.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

using System.Collections.Concurrent;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlugIns;
using Nito.AsyncEx;

/// <summary>
/// The default drop generator.
/// </summary>
public class DefaultDropGenerator : IDropGenerator
{
    /// <summary>
    /// The amount of money which is dropped at least, and added to the gained experience.
    /// </summary>
    private const int BaseMoneyDrop = 7;

    /// <summary>
    /// The maximum difference between the level of a monster and the drop level of a randomly
    /// selected item, so that a monster doesn't drop items which are far below its level.
    /// It doesn't apply to items which are configured explicitly in a drop item group.
    /// </summary>
    private const int DropLevelMaxGap = 12;

    private const int SkillDropChancePercent = 50;

    private const byte DefaultMaxItemOptionLevelDrop = 3;
    private const byte MinItemOptionLevelDrop = 1;
    private const byte MaxItemOptionLevelDrop = 4;

    /// <summary>
    /// A re-usable list of drop item groups.
    /// </summary>
    private readonly List<DropItemGroup> _chanceDropGroups = new(64);
    private readonly List<DropItemGroup> _guaranteedDropGroups = new(16);

    private readonly AsyncLock _lock = new();
    private readonly IRandomizer _randomizer;
    private readonly IList<ItemDefinition> _ancientItems;
    private readonly IList<ItemDefinition> _droppableItems;
    private readonly IList<ItemDefinition>?[] _droppableItemsPerMonsterLevel = new IList<ItemDefinition>?[byte.MaxValue + 1];
    private readonly IList<ItemDefinition>?[] _droppableSocketItemsPerMonsterLevel = new IList<ItemDefinition>?[byte.MaxValue + 1];
    private readonly ConcurrentDictionary<(int MonsterLevel, int MinimumDropLevel, int MaximumDropLevel), IList<ItemDefinition>> _excellentItemsWithMapDropLevels = new();

    private readonly byte _maxItemOptionLevelDrop;
    private readonly byte _excellentItemDropLevelDelta;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultDropGenerator" /> class.
    /// </summary>
    /// <param name="config">The configuration.</param>
    /// <param name="randomizer">The randomizer.</param>
    public DefaultDropGenerator(GameConfiguration config, IRandomizer randomizer)
    {
        this._excellentItemDropLevelDelta = config.ExcellentItemDropLevelDelta;
        this._randomizer = randomizer;
        this._maxItemOptionLevelDrop = IsValidOptionLevelDrop(config.MaximumItemOptionLevelDrop)
            ? config.MaximumItemOptionLevelDrop
            : DefaultMaxItemOptionLevelDrop;
        this._droppableItems = config.Items.Where(i => i.DropsFromMonsters).ToList();
        this._ancientItems = this._droppableItems.Where(
            i => i.PossibleItemSetGroups.Any(
                g => g.Options?.PossibleOptions.Any(
                    o => object.Equals(o.OptionType, ItemOptionTypes.AncientOption)) ?? false))
            .ToList();
    }

    /// <summary>
    /// Gets or sets the provider of the excellent option rates, see <see cref="ExcellentOptionRatesPlugIn"/>.
    /// When it provides rates, they apply to the excellent items, unless their drop group overrides the excellent option chance or count.
    /// </summary>
    public Func<ExcellentOptionRatesConfiguration?>? ExcellentOptionRatesProvider { get; set; }

    /// <inheritdoc/>
    public async ValueTask<(IEnumerable<Item> Items, uint? Money)> GenerateItemDropsAsync(MonsterDefinition monster, int gainedExperience, Player player)
    {
        var character = player.SelectedCharacter;
        var map = player.CurrentMap?.Definition;
        if (map is null || character is null)
        {
            return ([], null);
        }

        using var l = await this._lock.LockAsync().ConfigureAwait(false);
        this._guaranteedDropGroups.Clear();
        this._chanceDropGroups.Clear();

        // Usually the level of the monster.
        var dropLevel = MonsterDropLevelsPlugIn.GetDropLevel(player.GameContext, monster);
        if (monster.ObjectKind == NpcObjectKind.Destructible)
        {
            this.PartitionDropGroups(monster.DropItemGroups ?? []);
        }
        else
        {
            this.PartitionDropGroups(monster.DropItemGroups ?? []);
            this.PartitionDropGroups(character.DropItemGroups ?? [], monster, dropLevel);
            this.PartitionDropGroups(map.DropItemGroups ?? [], monster, dropLevel);
            this.PartitionDropGroups(await GetQuestItemGroupsAsync(player).ConfigureAwait(false) ?? [], monster, dropLevel);
        }

        uint money = 0;
        var itemDropRate = 1.0 + (player.Attributes?[Stats.BonusItemDropRate] ?? 0);
        var excellentDropLevels = MapExcellentDropLevelsPlugIn.GetDropLevels(player.GameContext, map);
        var (droppedItems, moneyResult) = this.GenerateDrops(monster, dropLevel, gainedExperience, itemDropRate, excellentDropLevels);
        if (moneyResult > 0)
        {
            money = moneyResult;
        }

        this._guaranteedDropGroups.Clear();
        this._chanceDropGroups.Clear();
        return (droppedItems ?? Enumerable.Empty<Item>(), money > 0 ? money : null);
    }

    /// <inheritdoc/>
    public Item? GenerateItemDrop(DropItemGroup group)
    {
        return this.GenerateItemDrop(group, group.PossibleItems);
    }

    /// <inheritdoc/>
    public (Item? Item, uint? Money, ItemDropEffect DropEffect) GenerateItemDrop(IEnumerable<DropItemGroup> groups)
    {
        var group = this.SelectRandomGroup(groups.OrderBy(group => group.Chance), 1.0);
        if (group is null)
        {
            return (null, null, ItemDropEffect.Undefined);
        }

        var dropEffect = ItemDropEffect.Undefined;
        if (group is ItemDropItemGroup itemDropItemGroup)
        {
            dropEffect = itemDropItemGroup.DropEffect;

            if (group.ItemType == SpecialItemType.Money)
            {
                return (null, (uint)itemDropItemGroup.MoneyAmount, dropEffect);
            }
        }

        return (this.GenerateItemDrop(group), null, dropEffect);
    }

    /// <summary>
    /// Gets a random item.
    /// </summary>
    /// <param name="monsterLevel">The monster level.</param>
    /// <param name="isSocketItem">If set to <c>true</c>, it selects only socket items; otherwise, only items without sockets.</param>
    /// <returns>A random item.</returns>
    protected Item? GenerateRandomItem(int monsterLevel, bool isSocketItem)
    {
        var possible = this.GetPossibleList(monsterLevel, isSocketItem);
        var item = this.GenerateRandomItem(possible);
        if (item is null)
        {
            return null;
        }

        item.Level = GetItemLevelByMonsterLevel(item.Definition!, monsterLevel);
        item.Durability = item.GetMaximumDurabilityOfOnePiece();
        return item;
    }

    /// <summary>
    /// Applies random options to the item.
    /// </summary>
    /// <param name="item">The item.</param>
    protected void ApplyRandomOptions(Item item)
    {
        foreach (var option in item.Definition!.PossibleItemOptions.Where(o =>
            o.AddsRandomly &&
            !o.PossibleOptions.Any(po => object.Equals(po.OptionType, ItemOptionTypes.Excellent))))
        {
            this.ApplyOption(item, option);
        }

        if (item.Definition.MaximumSockets > 0)
        {
            item.SocketCount = this._randomizer.NextInt(1, item.Definition.MaximumSockets + 1);
        }

        if (item.CanHaveSkill())
        {
            item.HasSkill = this._randomizer.NextRandomBool(SkillDropChancePercent);
        }
    }

    /// <summary>
    /// Gets a random excellent item.
    /// </summary>
    /// <param name="monsterLevel">The monster level, if it's a monster drop.</param>
    /// <param name="possibleItems">The possible items, if the drop is from an item box (e.g. box of kundun).</param>
    /// <param name="dropGroup">The drop group, which may override the chance and the maximum number of excellent options.</param>
    /// <param name="mapDropLevels">The drop levels of the excellent items on the map, if it's a monster drop, see <see cref="MapExcellentDropLevelsPlugIn"/>.</param>
    /// <returns>A random excellent item.</returns>
    protected Item? GenerateRandomExcellentItem(int monsterLevel = 0, ICollection<ItemDefinition>? possibleItems = null, DropItemGroup? dropGroup = null, MapExcellentDropLevelsConfiguration.MapDropLevels? mapDropLevels = null)
    {
        if (monsterLevel < this._excellentItemDropLevelDelta && possibleItems is null)
        {
            return null;
        }

        var possible = possibleItems ?? this.GetPossibleExcellentList(monsterLevel - this._excellentItemDropLevelDelta, mapDropLevels);

        // Socket items can't be excellent, so they are never selected for an excellent drop.
        var withoutSocketItems = possible?.Where(it => it.MaximumSockets == 0).ToList();
        var item = this.GenerateRandomItem(withoutSocketItems);
        if (item is null)
        {
            return null;
        }

        item.HasSkill = item.CanHaveSkill(); // every excellent item got skill

        this.AddRandomExcOptions(item, dropGroup);
        item.Durability = item.GetMaximumDurabilityOfOnePiece();
        return item;
    }

    /// <summary>
    /// Gets a random ancient item.
    /// </summary>
    /// <returns>A random ancient item.</returns>
    protected Item? GenerateRandomAncient()
    {
        var item = this.GenerateRandomItem(this._ancientItems);
        if (item is null)
        {
            return null;
        }

        item.HasSkill = item.CanHaveSkill(); // every ancient item got skill

        this.ApplyRandomAncientOption(item);
        item.Durability = item.GetMaximumDurabilityOfOnePiece();
        return item;
    }

    private static byte GetItemLevelByMonsterLevel(ItemDefinition itemDefinition, int monsterLevel)
    {
        return Math.Min((byte)((monsterLevel - itemDefinition.DropLevel) / 3), itemDefinition.MaximumItemLevel);
    }

    private static async ValueTask<IEnumerable<DropItemGroup>> GetQuestItemGroupsAsync(Player player)
    {
        if (player.SelectedCharacter is not { } character)
        {
            return [];
        }

        if (player.Party is { } party)
        {
            return await party.GetQuestDropItemGroupsAsync(player).ConfigureAwait(false);
        }

        return character.GetQuestDropItemGroups();
    }

    private static bool IsGroupRelevant(MonsterDefinition monsterDefinition, int dropLevel, DropItemGroup group)
    {
        if (group.MinimumMonsterLevel.HasValue && dropLevel < group.MinimumMonsterLevel)
        {
            return false;
        }

        if (group.MaximumMonsterLevel.HasValue && dropLevel > group.MaximumMonsterLevel)
        {
            return false;
        }

        if (group.Monster is { } monster && !monster.Equals(monsterDefinition))
        {
            return false;
        }

        return true;
    }

    private static bool IsValidOptionLevelDrop(byte value)
        => value is >= MinItemOptionLevelDrop and <= MaxItemOptionLevelDrop;

    private static bool CanDropAtMonsterLevel(ItemDefinition itemDefinition, int monsterLevel)
    {
        if (itemDefinition.DropLevel > monsterLevel)
        {
            return false;
        }

        return itemDefinition.MaximumDropLevel is not { } maxDropLevel || monsterLevel <= maxDropLevel;
    }

    /// <summary>
    /// Gets the chance of a drop item group, raised by the item drop rate when it drops items.
    /// </summary>
    /// <param name="group">The drop item group.</param>
    /// <param name="itemDropRate">The item drop rate of the player, 1.0 by default.</param>
    /// <returns>The chance of the group.</returns>
    private static double GetChance(DropItemGroup group, double itemDropRate)
    {
        return group.ItemType == SpecialItemType.Money ? group.Chance : group.Chance * itemDropRate;
    }

    private (IList<Item>? Items, uint Money) GenerateDrops(MonsterDefinition monster, int dropLevel, int gainedExperience, double itemDropRate, MapExcellentDropLevelsConfiguration.MapDropLevels? excellentDropLevels)
    {
        uint money = 0;
        List<Item>? droppedItems = null;
        var remainingDrops = monster.NumberOfMaximumItemDrops;

        // Guaranteed groups.
        foreach (var group in this._guaranteedDropGroups)
        {
            if (remainingDrops <= 0)
            {
                break;
            }

            var item = this.GenerateItemDropOrMoney(monster, dropLevel, group, gainedExperience, excellentDropLevels, out var droppedMoney);
            if (item is not null)
            {
                droppedItems ??= new List<Item>(monster.NumberOfMaximumItemDrops);
                droppedItems.Add(item);
            }

            if (droppedMoney is not null)
            {
                money = (uint)Math.Min((long)money + droppedMoney.Value, int.MaxValue);
            }

            remainingDrops--;
        }

        // Chance based groups.
        if (remainingDrops > 0 && this._chanceDropGroups.Count > 0)
        {
            double totalChance = 0;
            foreach (var group in this._chanceDropGroups)
            {
                totalChance += GetChance(group, itemDropRate);
            }

            for (int i = 0; i < remainingDrops; i++)
            {
                var group = this.SelectRandomGroup(this._chanceDropGroups, totalChance, itemDropRate);
                if (group is null)
                {
                    continue;
                }

                var item = this.GenerateItemDropOrMoney(monster, dropLevel, group, gainedExperience, excellentDropLevels, out var droppedMoney);
                if (item is not null)
                {
                    droppedItems ??= new List<Item>(monster.NumberOfMaximumItemDrops);
                    droppedItems.Add(item);
                }

                if (droppedMoney is not null)
                {
                    money = (uint)Math.Min((long)money + droppedMoney.Value, int.MaxValue);
                }
            }
        }

        return (droppedItems, money);
    }

    private void PartitionDropGroups(IEnumerable<DropItemGroup> groups, MonsterDefinition? monster = null, int dropLevel = 0)
    {
        foreach (var group in groups)
        {
            if (monster is not null && !IsGroupRelevant(monster, dropLevel, group))
            {
                continue;
            }

            if (group.Chance >= 1.0)
            {
                this._guaranteedDropGroups.Add(group);
            }
            else
            {
                this._chanceDropGroups.Add(group);
            }
        }
    }

    private Item? GenerateItemDrop(DropItemGroup selectedGroup, ICollection<ItemDefinition> possibleItems)
    {
        var item = selectedGroup.ItemType switch
        {
            SpecialItemType.Ancient => this.GenerateRandomAncient(),
            SpecialItemType.Excellent => this.GenerateRandomExcellentItem(possibleItems: possibleItems, dropGroup: selectedGroup),
            _ => this.GenerateRandomItem(possibleItems),
        };

        if (item is null)
        {
            return null;
        }

        if (item.Durability == 0)
        {
            item.Durability = item.GetMaximumDurabilityOfOnePiece();
        }

        if (selectedGroup is ItemDropItemGroup itemDropItemGroup)
        {
            item.Level = (byte)this._randomizer.NextInt(itemDropItemGroup.MinimumLevel, itemDropItemGroup.MaximumLevel + 1);
        }
        else if (selectedGroup.ItemLevel is { } itemLevel)
        {
            item.Level = itemLevel;
        }
        else
        {
            // no level defined, so it stays at 0.
        }

        item.Level = Math.Min(item.Level, item.Definition!.MaximumItemLevel);

        return item;
    }

    private void ApplyOption(Item item, ItemOptionDefinition option)
    {
        for (int i = 0; i < option.MaximumOptionsPerItem; i++)
        {
            if (this._randomizer.NextRandomBool(option.AddChance))
            {
                var remainingOptions = option.PossibleOptions.Where(possibleOption => item.ItemOptions.All(link => link.ItemOption != possibleOption));
                var newOption = remainingOptions.SelectRandom(this._randomizer);
                if (newOption is null)
                {
                    break;
                }

                var itemOptionLink = new ItemOptionLink
                {
                    ItemOption = newOption,
                    Level = newOption.LevelDependentOptions
                        .Select(ldo => ldo.Level)
                        .Concat(newOption.LevelDependentOptions.Count > 0 ? [1] : []) // For base def/dmg opts level 1 is not an ItemOptionOfLevel entry
                        .Distinct()
                        .Where(l => l <= this._maxItemOptionLevelDrop)
                        .DefaultIfEmpty(0)
                        .SelectRandom(),
                };
                item.ItemOptions.Add(itemOptionLink);
            }
        }
    }

    private Item? GenerateRandomItem(ICollection<ItemDefinition>? possibleItems)
    {
        if (possibleItems is null || possibleItems.Count == 0)
        {
            return null;
        }

        if (possibleItems.Any(definition => !definition.IsActive))
        {
            possibleItems = possibleItems.Where(definition => definition.IsActive).ToList();
            if (possibleItems.Count == 0)
            {
                return null;
            }
        }

        var item = new TemporaryItem
        {
            Definition = possibleItems.ElementAt(this._randomizer.NextInt(0, possibleItems.Count)),
        };

        this.ApplyRandomOptions(item);

        return item;
    }

    private void ApplyRandomAncientOption(Item item)
    {
        var ancientSet = item.Definition?.PossibleItemSetGroups
            .Where(g => g!.Options?.PossibleOptions.Any(o => object.Equals(o.OptionType, ItemOptionTypes.AncientOption)) ?? false)
            .SelectRandom(this._randomizer);
        if (ancientSet is null)
        {
            return;
        }

        var itemOfSet = ancientSet.Items.First(i => object.Equals(i.ItemDefinition, item.Definition));
        item.ItemSetGroups.Add(itemOfSet);

        // For example: +5str or +10str.
        if (itemOfSet.BonusOption is { } bonusOption)
        {
            var bonusOptionLink = new ItemOptionLink();
            bonusOptionLink.ItemOption = bonusOption;
            bonusOptionLink.Level = bonusOption.LevelDependentOptions.Select(o => o.Level).SelectRandom();
            item.ItemOptions.Add(bonusOptionLink);
        }
    }

    private void AddRandomExcOptions(Item item, DropItemGroup? dropGroup)
    {
        var excellentOptions = item.Definition!.PossibleItemOptions.FirstOrDefault(
            o => o.PossibleOptions.Any(p => object.Equals(p.OptionType, ItemOptionTypes.Excellent)));

        if (excellentOptions is null)
        {
            return;
        }

        // A drop source, like a specific level of the Box of Kundun, can override the chance and the
        // maximum count of its excellent options. Otherwise, the values of the item definition apply.
        if (dropGroup?.ExcellentOptionsAddChance is null
            && dropGroup?.ExcellentOptionsMaximumOptionsPerItem is null
            && this.ExcellentOptionRatesProvider?.Invoke() is { } rates)
        {
            this.AddRandomExcOptions(item, excellentOptions, rates);
            return;
        }

        var maximumOptions = Math.Max(0, dropGroup?.ExcellentOptionsMaximumOptionsPerItem ?? excellentOptions.MaximumOptionsPerItem);
        var addChance = dropGroup?.ExcellentOptionsAddChance ?? excellentOptions.AddChance;

        var existingOptionCount = item.ItemOptions.Count(o => object.Equals(o.ItemOption?.OptionType, ItemOptionTypes.Excellent));

        for (int i = existingOptionCount; i < maximumOptions; i++)
        {
            // The drop group may allow more options than the item definition provides. Add each option
            // only once and stop when there is nothing left, instead of searching forever.
            var remainingOptions = excellentOptions.PossibleOptions
                .Where(possibleOption => item.ItemOptions.All(link => !object.Equals(link.ItemOption, possibleOption)))
                .ToList();
            if (remainingOptions.Count == 0)
            {
                break;
            }

            if (i == 0)
            {
                // The first option is always added without a chance
                var newOption = remainingOptions.SelectRandom(this._randomizer);
                if (newOption is not null)
                {
                    item.ItemOptions.Add(new ItemOptionLink { ItemOption = newOption });
                }

                continue;
            }

            if (this._randomizer.NextRandomBool(addChance))
            {
                var newOption = remainingOptions.SelectRandom(this._randomizer);
                if (newOption is not null)
                {
                    item.ItemOptions.Add(new ItemOptionLink { ItemOption = newOption });
                }
            }
        }
    }

    /// <summary>
    /// Adds the excellent options and the luck in the way of the item exchange: three options with the chance of
    /// <see cref="ExcellentOptionRatesConfiguration.ThreeOptionsChance"/>, otherwise two with the chance of
    /// <see cref="ExcellentOptionRatesConfiguration.TwoOptionsChance"/>, otherwise one. The luck, which may have been
    /// added by the random options before, is replaced by one with the chance of <see cref="ExcellentOptionRatesConfiguration.LuckChance"/>.
    /// </summary>
    private void AddRandomExcOptions(Item item, ItemOptionDefinition excellentOptions, ExcellentOptionRatesConfiguration rates)
    {
        var optionCount = this._randomizer.NextRandomBool(rates.ThreeOptionsChance / 100.0) ? 3
            : this._randomizer.NextRandomBool(rates.TwoOptionsChance / 100.0) ? 2
            : 1;
        var existingOptionCount = item.ItemOptions.Count(o => object.Equals(o.ItemOption?.OptionType, ItemOptionTypes.Excellent));
        for (int i = existingOptionCount; i < optionCount; i++)
        {
            var newOption = excellentOptions.PossibleOptions
                .Where(possibleOption => item.ItemOptions.All(link => !object.Equals(link.ItemOption, possibleOption)))
                .SelectRandom(this._randomizer);
            if (newOption is null)
            {
                break;
            }

            item.ItemOptions.Add(new ItemOptionLink { ItemOption = newOption });
        }

        var luck = item.Definition!.PossibleItemOptions
            .SelectMany(o => o.PossibleOptions)
            .FirstOrDefault(o => object.Equals(o.OptionType, ItemOptionTypes.Luck));
        if (luck is null)
        {
            return;
        }

        foreach (var luckLink in item.ItemOptions.Where(link => object.Equals(link.ItemOption?.OptionType, ItemOptionTypes.Luck)).ToList())
        {
            item.ItemOptions.Remove(luckLink);
        }

        if (this._randomizer.NextRandomBool(rates.LuckChance / 100.0))
        {
            item.ItemOptions.Add(new ItemOptionLink { ItemOption = luck });
        }
    }

    private Item? GenerateItemDropOrMoney(MonsterDefinition monster, int dropLevel, DropItemGroup selectedGroup, int gainedExperience, MapExcellentDropLevelsConfiguration.MapDropLevels? excellentDropLevels, out uint? droppedMoney)
    {
        droppedMoney = null;

        if (selectedGroup.PossibleItems?.Count > 0)
        {
            return this.GenerateItemFromGroup(monster, dropLevel, selectedGroup);
        }

        var item = this.GenerateSpecialItem(dropLevel, selectedGroup, excellentDropLevels);
        if (item is null && selectedGroup.ItemType == SpecialItemType.Money)
        {
            droppedMoney = (uint)Math.Min((long)Math.Max(gainedExperience, 0) + BaseMoneyDrop, int.MaxValue);
        }

        return item;
    }

    private Item? GenerateItemFromGroup(MonsterDefinition monster, int dropLevel, DropItemGroup selectedGroup)
    {
        var isDropSpecificForMonster = monster.DropItemGroups.Contains(selectedGroup);
        if (isDropSpecificForMonster)
        {
            return this.GenerateItemDrop(selectedGroup, selectedGroup.PossibleItems!);
        }

        // The items of the group are configured explicitly, so only their own drop level
        // range applies. The drop level gap is just for randomly selected items, see GetPossibleList.
        var filteredPossibleItems = selectedGroup.PossibleItems!
            .Where(it => CanDropAtMonsterLevel(it, dropLevel))
            .ToList();

        return this.GenerateItemDrop(selectedGroup, filteredPossibleItems);
    }

    private Item? GenerateSpecialItem(int monsterLevel, DropItemGroup selectedGroup, MapExcellentDropLevelsConfiguration.MapDropLevels? excellentDropLevels)
    {
        return selectedGroup.ItemType switch
        {
            SpecialItemType.Ancient => this.GenerateRandomAncient(),
            SpecialItemType.Excellent => this.GenerateRandomExcellentItem(monsterLevel, dropGroup: selectedGroup, mapDropLevels: excellentDropLevels),
            SpecialItemType.RandomItem => this.GenerateRandomItem(monsterLevel, false),
            SpecialItemType.SocketItem => this.GenerateRandomItem(monsterLevel, true),
            _ => null,
        };
    }

    private DropItemGroup? SelectRandomGroup(IEnumerable<DropItemGroup> groups, double totalChance, double itemDropRate = 1.0)
    {
        var remainingThreshold = this._randomizer.NextDouble();
        if (totalChance > 1.0)
        {
            remainingThreshold *= totalChance;
        }

        foreach (var group in groups)
        {
            var chance = GetChance(group, itemDropRate);
            if (remainingThreshold > chance)
            {
                remainingThreshold -= chance;
            }
            else
            {
                return group;
            }
        }

        return null;
    }

    private IList<ItemDefinition>? GetPossibleList(int monsterLevel, bool isSocketItem = false)
    {
        if (monsterLevel is < byte.MinValue or > byte.MaxValue)
        {
            return null;
        }

        var cache = isSocketItem ? this._droppableSocketItemsPerMonsterLevel : this._droppableItemsPerMonsterLevel;
        return cache[monsterLevel]
            ??= (from it in this._droppableItems
                 where CanDropAtMonsterLevel(it, monsterLevel)
                       && (it.DropLevel > monsterLevel - DropLevelMaxGap)
                       && (it.MaximumSockets > 0) == isSocketItem
                 select it).ToList();
    }

    /// <summary>
    /// Gets the items which may be selected randomly for an excellent drop. When the map sets the drop levels
    /// of the excellent items, the equipment (items which can be worn) is selected within these drop levels,
    /// regardless of the monster level. Other items are selected by the monster level as usual.
    /// </summary>
    private IList<ItemDefinition>? GetPossibleExcellentList(int monsterLevel, MapExcellentDropLevelsConfiguration.MapDropLevels? mapDropLevels)
    {
        if (mapDropLevels is null)
        {
            return this.GetPossibleList(monsterLevel);
        }

        if (monsterLevel is < byte.MinValue or > byte.MaxValue)
        {
            return null;
        }

        var key = (monsterLevel, mapDropLevels.MinimumDropLevel, mapDropLevels.MaximumDropLevel);
        return this._excellentItemsWithMapDropLevels.GetOrAdd(key, static (k, generator) => generator.CreatePossibleExcellentList(k), this);
    }

    private IList<ItemDefinition> CreatePossibleExcellentList((int MonsterLevel, int MinimumDropLevel, int MaximumDropLevel) key)
    {
        var otherItems = this.GetPossibleList(key.MonsterLevel)!.Where(it => it.ItemSlot is null);
        var equipment = this._droppableItems.Where(it => it.ItemSlot is not null
            && it.DropLevel >= key.MinimumDropLevel
            && it.DropLevel <= key.MaximumDropLevel
            && (it.MaximumDropLevel is not { } maximumMonsterLevel || key.MonsterLevel <= maximumMonsterLevel)
            && it.MaximumSockets == 0);
        return otherItems.Concat(equipment).ToList();
    }
}
