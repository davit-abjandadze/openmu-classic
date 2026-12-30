// <copyright file="ExchangeSnapshot.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.ItemExchange;

using MUnique.OpenMU.DataModel.Configuration.Items;

/// <summary>A player's ordered rewards and exact inventory instances at window open.</summary>
public sealed class ExchangeSnapshot
{
    private readonly Dictionary<byte, Func<bool>> _unchanged;

    /// <summary>Initializes a new instance of the <see cref="ExchangeSnapshot"/> class.</summary>
    /// <param name="player">The inventory owner.</param>
    /// <param name="configuration">The active exchange settings.</param>
    internal ExchangeSnapshot(Player player, ItemExchangeConfiguration configuration)
    {
        this.Configuration = configuration;
        var definitions = player.GameContext.Configuration.Items
            .Where(i => i.IsActive && i.Name.ValueInNeutralLanguage is not null)
            .ToLookup(i => i.Name.ValueInNeutralLanguage!, StringComparer.OrdinalIgnoreCase);
        this.Targets = configuration.Tiers.SelectMany(t => t.TargetItems)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => definitions[name].FirstOrDefault()).OfType<ItemDefinition>().ToList();
        this.Inputs = (player.Inventory?.Items ?? []).Where(IsInput).ToDictionary(i => i.ItemSlot);
        this._unchanged = this.Inputs.ToDictionary(pair => pair.Key, pair => CaptureVersion(pair.Value));
    }

    /// <summary>Gets the single-use identifier for this view.</summary>
    public Guid Token { get; } = Guid.NewGuid();

    /// <summary>Gets the current exchange settings.</summary>
    public ItemExchangeConfiguration Configuration { get; }

    /// <summary>Gets the ordered targets.</summary>
    public IReadOnlyList<ItemDefinition> Targets { get; }

    /// <summary>Gets the inventory instances by original slot.</summary>
    public IReadOnlyDictionary<byte, Item> Inputs { get; }

    /// <summary>Determines whether an item can be given in at all: an excellent item which is neither equipped nor in the personal store.</summary>
    /// <param name="item">The item.</param>
    /// <returns>Whether it can be given in.</returns>
    internal static bool IsInput(Item item)
        => item.ItemSlot > InventoryConstants.LastEquippableItemSlotIndex
           && item.ItemSlot < InventoryConstants.FirstStoreItemSlotIndex
           && item.Definition is not null && item.IsExcellent();

    /// <summary>Resolves a complete selection, rejecting changes since the preview.</summary>
    /// <param name="inventory">The current inventory.</param>
    /// <param name="slots">The selected slot numbers.</param>
    /// <param name="target">The item which the player wants.</param>
    /// <param name="configuration">The current exchange settings.</param>
    /// <returns>The exact items, or null for a rejected selection.</returns>
    internal IReadOnlyList<Item>? Resolve(IStorage inventory, byte[] slots, ItemDefinition target, ItemExchangeConfiguration configuration)
    {
        var required = configuration.RequiredItems;
        if (required <= 0 || slots.Length != required || slots.Distinct().Count() != required)
        {
            return null;
        }

        var items = new List<Item>(required);
        foreach (var slot in slots)
        {
            if (!this.Inputs.TryGetValue(slot, out var item) || !ReferenceEquals(inventory.GetItem(slot), item)
                || item.ItemSlot != slot || !this._unchanged[slot]() || !IsInput(item) || !configuration.Accepts(target, item.Definition!))
            {
                return null;
            }

            items.Add(item);
        }

        return items;
    }

    private static Func<bool> CaptureVersion(Item item)
    {
        var state = (item.Definition, item.Level, item.HasSkill);
        var options = item.ItemOptions.Select(o => (o.ItemOption, o.Level)).ToArray();
        return () => state == (item.Definition, item.Level, item.HasSkill)
            && options.SequenceEqual(item.ItemOptions.Select(o => (o.ItemOption, o.Level)));
    }
}
