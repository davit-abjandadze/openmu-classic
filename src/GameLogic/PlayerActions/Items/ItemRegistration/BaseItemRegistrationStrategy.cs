// <copyright file="BaseItemRegistrationStrategy.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Items.ItemRegistration;

using System;
using System.Linq;
using System.Threading.Tasks;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.ItemRegistration;
using MUnique.OpenMU.GameLogic.Views.Inventory;

/// <summary>
/// A base strategy for item registration that implements common registration logic.
/// </summary>
public abstract class BaseItemRegistrationStrategy : IItemRegistrationStrategy
{
    /// <inheritdoc />
    public short Key => this.NpcNumber;

    /// <inheritdoc />
    public abstract short NpcNumber { get; }

    /// <summary>
    /// Gets the target stat attribute which counts the current registered items.
    /// </summary>
    public abstract AttributeDefinition? TargetStat { get; }

    /// <summary>
    /// Gets the target stat attribute which counts the total historical registered items.
    /// </summary>
    public abstract AttributeDefinition? TargetTotalStat { get; }

    /// <inheritdoc />
    public abstract ValueTask OpenDialogAsync(Player player);

    /// <inheritdoc />
    /// <remarks>
    /// All accepted pieces of the inventory are registered at once, as long as the reward fits.
    /// </remarks>
    public virtual async ValueTask RegisterAsync(Player player, NpcItemRegistrationRule rule)
    {
        if (!GetAcceptedItems(player, rule).Any())
        {
            await player.ShowBlueMessageAsync("You don't have the required item in your inventory.").ConfigureAwait(false);
            await this.OnMissingItemAsync(player).ConfigureAwait(false);
            return;
        }

        var registration = await player.RunPersistenceExclusiveAsync(() => this.TryRegisterAsync(player, rule)).ConfigureAwait(false);
        if (registration.Count > 0)
        {
            await this.ShowRegistrationAsync(player, rule, registration).ConfigureAwait(false);
            await player.SaveProgressAsync().ConfigureAwait(false);
        }

        if (registration.HasNoSpace)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemRegistrationInventoryFull)).ConfigureAwait(false);
        }
        else if (registration.Count < registration.Available)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemRegistrationMoneyLimit), registration.Available - registration.Count).ConfigureAwait(false);
        }
        else
        {
            // Everything was registered.
        }

        await this.OnRegistrationCompletedAsync(player).ConfigureAwait(false);
    }

    /// <summary>
    /// Called when the player is missing the required item.
    /// Can be overridden to send specific response packets to the client.
    /// </summary>
    /// <param name="player">The player.</param>
    protected virtual ValueTask OnMissingItemAsync(Player player)
    {
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Called when a registration action is successfully completed (even if it didn't reach the target count yet).
    /// Can be overridden to send specific response packets to the client.
    /// </summary>
    /// <param name="player">The player.</param>
    protected virtual ValueTask OnRegistrationCompletedAsync(Player player)
    {
        return ValueTask.CompletedTask;
    }

    private static IEnumerable<Item> GetAcceptedItems(Player player, NpcItemRegistrationRule rule)
        => player.Inventory?.Items.Where(rule.Accepts) ?? [];

    /// <summary>
    /// Gets the number of pieces which can be registered without exceeding the maximum money of the inventory.
    /// </summary>
    private static int GetPossibleCount(Player player, NpcItemRegistrationRule rule, int available, int registered, int requiredCount)
    {
        if (rule.RewardZen <= 0)
        {
            return available;
        }

        var freeMoney = Math.Max(0L, (long)player.GameContext.Configuration.MaximumInventoryMoney - player.Money);
        var possibleRewards = freeMoney / rule.RewardZen;
        var possibleCount = ((possibleRewards + 1) * requiredCount) - 1 - registered;
        return (int)Math.Clamp(possibleCount, 0, available);
    }

    private static List<(ItemDefinition Definition, int Count)> SelectBonusItems(Player player, NpcItemRegistrationRule rule, int count)
    {
        var candidates = rule.GetBonusItemDefinitions(player.GameContext.Configuration).ToList();
        if (candidates.Count == 0)
        {
            return [];
        }

        return Enumerable.Range(0, count)
            .Select(_ => candidates[Rand.NextInt(0, candidates.Count)])
            .GroupBy(definition => definition)
            .Select(group => (group.Key, group.Count()))
            .ToList();
    }

    /// <summary>
    /// Adds the bonus items to the inventory; pieces of the same item lie in one stack, if possible.
    /// </summary>
    /// <returns>The added items, or <c>null</c> if they don't fit. Then, nothing is added.</returns>
    private static async ValueTask<List<Item>?> TryAddBonusItemsAsync(Player player, IEnumerable<(ItemDefinition Definition, int Count)> bonusItems)
    {
        var added = new List<Item>();
        foreach (var (definition, count) in bonusItems)
        {
            for (var rest = count; rest > 0;)
            {
                var item = player.PersistenceContext.CreateNew<Item>();
                item.Definition = definition;
                item.Durability = definition.Durability;
                var pieces = 1;
                if (item.IsStackable())
                {
                    pieces = Math.Min(rest, item.GetMaximumStackSize());
                    item.Durability = pieces;
                }

                if (!await player.Inventory!.AddItemAsync(item).ConfigureAwait(false))
                {
                    await player.PersistenceContext.DeleteAsync(item).ConfigureAwait(false);
                    foreach (var addedItem in added)
                    {
                        await player.Inventory.RemoveItemAsync(addedItem).ConfigureAwait(false);
                        await player.PersistenceContext.DeleteAsync(addedItem).ConfigureAwait(false);
                    }

                    return null;
                }

                added.Add(item);
                rest -= pieces;
            }
        }

        return added;
    }

    private static async ValueTask TakeItemsAsync(Player player, NpcItemRegistrationRule rule, Registration registration)
    {
        var rest = registration.Count;
        foreach (var item in GetAcceptedItems(player, rule).OrderBy(i => i.GetPieces()).ToList())
        {
            var pieces = item.GetPieces();
            if (pieces > rest)
            {
                if (rest > 0)
                {
                    item.Durability -= rest;
                    registration.ReducedItem = item;
                }

                return;
            }

            await player.Inventory!.RemoveItemAsync(item).ConfigureAwait(false);
            await player.PersistenceContext.DeleteAsync(item).ConfigureAwait(false);
            registration.RemovedItems.Add(item);
            rest -= pieces;
        }
    }

    private static async ValueTask DropRewardsAsync(Player player, NpcItemRegistrationRule rule, int rewardCount)
    {
        if (rule.RewardDropItemGroup is not { } dropGroup || player.CurrentMap is not { } map)
        {
            return;
        }

        for (var i = 0; i < rewardCount; i++)
        {
            if (Rand.NextRandomBool(dropGroup.Chance)
                && player.GameContext.DropGenerator.GenerateItemDrop(dropGroup) is { } item)
            {
                await map.AddAsync(new DroppedItem(item, map.Terrain.GetRandomCoordinate(player.Position, 2), map, player)).ConfigureAwait(false);
            }
        }
    }

    private static StatAttribute? FindStat(Player player, AttributeDefinition statDefinition)
        => player.SelectedCharacter?.Attributes.FirstOrDefault(a => a.Definition is not null && (a.Definition == statDefinition || a.Definition.Id == statDefinition.Id));

    private static int GetStat(Player player, AttributeDefinition? statDefinition)
        => statDefinition is null ? 0 : (int)(FindStat(player, statDefinition)?.Value ?? player.Attributes?[statDefinition] ?? 0);

    private static void SetStat(Player player, AttributeDefinition? statDefinition, int value)
    {
        if (statDefinition is null || player.SelectedCharacter is not { } character)
        {
            return;
        }

        if (FindStat(player, statDefinition) is not { } stat)
        {
            var trackedDefinition = player.GameContext.Configuration.Attributes?.FirstOrDefault(a => a.Id == statDefinition.Id) ?? statDefinition;
            stat = player.PersistenceContext.CreateNew<StatAttribute>(trackedDefinition, 0);
            character.Attributes.Add(stat);
        }

        stat.Value = value;
        if (player.Attributes is { } attributes)
        {
            attributes[statDefinition] = value;
        }
    }

    /// <summary>
    /// Registers as many pieces as possible and gives the reward. It's executed within the persistence lock of the player,
    /// so that a save never contains only a part of it.
    /// </summary>
    private async ValueTask<Registration> TryRegisterAsync(Player player, NpcItemRegistrationRule rule)
    {
        var registration = new Registration { Available = GetAcceptedItems(player, rule).Sum(item => item.GetPieces()) };

        // Without a stat to count the registered items, a reward can only be given for each single item.
        var requiredCount = this.TargetStat is null ? 1 : Math.Max(1, rule.RequiredItemsCount);
        var registered = GetStat(player, this.TargetStat);
        var total = GetStat(player, this.TargetTotalStat);
        var count = GetPossibleCount(player, rule, registration.Available, registered, requiredCount);
        if (count == 0)
        {
            return registration;
        }

        var bonusCount = rule.ItemsPerBonus > 0 ? ((total + count) / rule.ItemsPerBonus) - (total / rule.ItemsPerBonus) : 0;
        if (await TryAddBonusItemsAsync(player, SelectBonusItems(player, rule, bonusCount)).ConfigureAwait(false) is not { } bonusItems)
        {
            registration.HasNoSpace = true;
            return registration;
        }

        registration.Count = count;
        registration.Total = total + count;
        registration.RewardCount = (registered + count) / requiredCount;
        registration.BonusItems = bonusItems;
        await TakeItemsAsync(player, rule, registration).ConfigureAwait(false);
        SetStat(player, this.TargetStat, (registered + count) % requiredCount);
        SetStat(player, this.TargetTotalStat, registration.Total);
        registration.MissingForNextReward = rule.ItemsPerBonus > 0
            ? rule.ItemsPerBonus - (registration.Total % rule.ItemsPerBonus)
            : requiredCount - ((registered + count) % requiredCount);

        if (registration.RewardCount > 0 && rule.RewardZen > 0)
        {
            var money = registration.RewardCount * rule.RewardZen;
            if (player.TryAddMoney(money))
            {
                registration.Money = money;
            }
        }

        return registration;
    }

    private async ValueTask ShowRegistrationAsync(Player player, NpcItemRegistrationRule rule, Registration registration)
    {
        foreach (var item in registration.RemovedItems)
        {
            await player.InvokeViewPlugInAsync<IItemRemovedPlugIn>(p => p.RemoveItemAsync(item.ItemSlot)).ConfigureAwait(false);
            player.GameContext.PlugInManager.GetPlugInPoint<IItemDestroyedPlugIn>()?.ItemDestroyed(item);
        }

        if (registration.ReducedItem is { } reducedItem)
        {
            await player.InvokeViewPlugInAsync<IItemDurabilityChangedPlugIn>(p => p.ItemDurabilityChangedAsync(reducedItem, false)).ConfigureAwait(false);
        }

        foreach (var item in registration.BonusItems)
        {
            await player.InvokeViewPlugInAsync<IItemAppearPlugIn>(p => p.ItemAppearAsync(item)).ConfigureAwait(false);
        }

        var rewards = registration.BonusItems.Select(item => $"{item.GetPieces()} x {item.Definition!.Name.GetTranslation(player.Culture)}").ToList();
        if (registration.Money > 0)
        {
            await player.InvokeViewPlugInAsync<IUpdateMoneyPlugIn>(p => p.UpdateMoneyAsync()).ConfigureAwait(false);
            rewards.Insert(0, $"{registration.Money.ToString("N0", player.Culture)} Zen");
        }

        await DropRewardsAsync(player, rule, registration.RewardCount).ConfigureAwait(false);
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemRegistrationDone), registration.Count, Math.Max(registration.Count, registration.Total)).ConfigureAwait(false);
        if (rewards.Count > 0)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemRegistrationReward), string.Join(", ", rewards)).ConfigureAwait(false);
        }

        if (this.TargetStat is not null && (rule.ItemsPerBonus > 0 || rule.RequiredItemsCount > 1))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemRegistrationNextReward), registration.MissingForNextReward).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The result of a registration.
    /// </summary>
    private sealed class Registration
    {
        /// <summary>
        /// Gets the number of pieces which the player had.
        /// </summary>
        public int Available { get; init; }

        /// <summary>
        /// Gets or sets the number of registered pieces.
        /// </summary>
        public int Count { get; set; }

        /// <summary>
        /// Gets or sets the number of pieces which the character registered so far.
        /// </summary>
        public int Total { get; set; }

        /// <summary>
        /// Gets or sets how often the required number of pieces was reached.
        /// </summary>
        public int RewardCount { get; set; }

        /// <summary>
        /// Gets or sets the number of pieces which are missing for the next bonus or reward.
        /// </summary>
        public int MissingForNextReward { get; set; }

        /// <summary>
        /// Gets or sets the received money.
        /// </summary>
        public int Money { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether nothing was registered because the bonus items don't fit into the inventory.
        /// </summary>
        public bool HasNoSpace { get; set; }

        /// <summary>
        /// Gets or sets the received bonus items.
        /// </summary>
        public IReadOnlyList<Item> BonusItems { get; set; } = [];

        /// <summary>
        /// Gets the completely registered items.
        /// </summary>
        public List<Item> RemovedItems { get; } = [];

        /// <summary>
        /// Gets or sets the stack of which only a part was registered.
        /// </summary>
        public Item? ReducedItem { get; set; }
    }
}
