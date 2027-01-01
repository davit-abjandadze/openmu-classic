// <copyright file="JewelStackExtensions.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

using MUnique.OpenMU.GameLogic.Views.Inventory;

/// <summary>
/// Extensions for the stacks of jewels in the inventory of a player.
/// </summary>
internal static class JewelStackExtensions
{
    /// <summary>
    /// Determines whether an item which the player buys is put onto a stack in the inventory.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="item">The item.</param>
    /// <returns><c>true</c>, if it's put onto a stack.</returns>
    /// <remarks>The bots count and use their jewels one by one, so theirs stay separate.</remarks>
    internal static bool PutsOnStack(this Player player, Item item)
        => item.IsStackable() && !(item.IsStackableJewel() && player.Account?.IsBot is true);

    /// <summary>
    /// Takes some jewels off a stack and puts them into a free slot of the inventory.
    /// The caller has to hold the persistence lock of the player.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="stack">The stack in the inventory of the player.</param>
    /// <param name="pieces">The number of jewels to take off.</param>
    /// <param name="keepRoomFor">An item which still has to fit into the inventory afterwards.</param>
    /// <returns>The jewels which were taken off; <c>null</c>, if the stack stays as it is.</returns>
    internal static async ValueTask<Item?> TrySplitJewelStackAsync(this Player player, Item stack, int pieces, Item? keepRoomFor = null)
    {
        // The backup of a trade or a crafting only knows the items and their slots. If that's cancelled, the
        // jewels which were taken off would vanish, while they're missing in the stack.
        if (player.Inventory is not { } inventory
            || player.BackupInventory is not null
            || !stack.IsStackableJewel()
            || !ReferenceEquals(inventory.GetItem(stack.ItemSlot), stack)
            || pieces < 1
            || pieces >= stack.GetPieces())
        {
            return null;
        }

        var part = player.PersistenceContext.CreateNew<Item>();
        part.Definition = stack.Definition;
        part.Level = stack.Level;
        part.Durability = pieces;
        if (!await TryAddAsync(inventory, part, keepRoomFor).ConfigureAwait(false))
        {
            await player.PersistenceContext.DeleteAsync(part).ConfigureAwait(false);
            return null;
        }

        stack.Durability -= pieces;
        await player.InvokeViewPlugInAsync<IItemDurabilityChangedPlugIn>(p => p.ItemDurabilityChangedAsync(stack, false)).ConfigureAwait(false);
        await player.InvokeViewPlugInAsync<IItemAppearPlugIn>(p => p.ItemAppearAsync(part)).ConfigureAwait(false);
        return part;
    }

    /// <summary>
    /// Joins the jewels of the same kind to as few stacks as possible. The stacks are in the first slots which had these jewels.
    /// The caller has to hold the persistence lock of the player.
    /// </summary>
    /// <param name="player">The player.</param>
    internal static async ValueTask JoinJewelStacksAsync(this Player player)
    {
        if (player.Inventory is not { } inventory)
        {
            return;
        }

        var kinds = inventory.Items
            .Where(item => item.IsStackableJewel() && item.ItemSlot >= InventoryConstants.EquippableSlotsCount)
            .GroupBy(item => (item.Definition, item.Level))
            .Select(kind => kind.OrderBy(item => item.ItemSlot).ToList())
            .ToList();
        foreach (var stacks in kinds)
        {
            await player.JoinStacksAsync(stacks).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Takes a number of pieces out of the inventory. A stack which has more than needed keeps the others.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="items">The items in the inventory of the player, which have enough pieces.</param>
    /// <param name="pieces">The number of pieces to take.</param>
    internal static async ValueTask DestroyInventoryPiecesAsync(this Player player, IEnumerable<Item> items, int pieces)
    {
        // The smallest stacks first, so that the fewest are left.
        foreach (var item in items.OrderBy(item => item.GetPieces()).ToList())
        {
            if (pieces <= 0)
            {
                return;
            }

            var available = item.GetPieces();
            if (available <= pieces)
            {
                await player.DestroyInventoryItemAsync(item).ConfigureAwait(false);
            }
            else
            {
                item.Durability -= pieces;
                await player.InvokeViewPlugInAsync<IItemDurabilityChangedPlugIn>(p => p.ItemDurabilityChangedAsync(item, false)).ConfigureAwait(false);
            }

            pieces -= available;
        }
    }

    /// <summary>
    /// Fills the first stacks with the jewels of the last ones.
    /// </summary>
    private static async ValueTask JoinStacksAsync(this Player player, IReadOnlyList<Item> stacks)
    {
        var last = stacks.Count - 1;
        for (var first = 0; first <= last; first++)
        {
            var target = stacks[first];
            var maximum = target.GetMaximumStackSize();
            var before = target.Durability;
            var emptied = new List<Item>();
            Item? rest = null;
            while (first < last && target.Durability < maximum)
            {
                var source = stacks[last];
                var pieces = Math.Min(maximum - target.Durability, source.Durability);
                target.Durability += pieces;
                source.Durability -= pieces;
                if (source.Durability > 0)
                {
                    rest = source;
                    break;
                }

                emptied.Add(source);
                last--;
            }

            foreach (var item in emptied)
            {
                await player.DestroyInventoryItemAsync(item).ConfigureAwait(false);
            }

            if (target.Durability > before)
            {
                await player.InvokeViewPlugInAsync<IItemDurabilityChangedPlugIn>(p => p.ItemDurabilityChangedAsync(target, false)).ConfigureAwait(false);
            }

            if (rest is not null)
            {
                await player.InvokeViewPlugInAsync<IItemDurabilityChangedPlugIn>(p => p.ItemDurabilityChangedAsync(rest, false)).ConfigureAwait(false);
            }
        }
    }

    private static async ValueTask<bool> TryAddAsync(IStorage inventory, Item part, Item? keepRoomFor)
    {
        if (keepRoomFor is null)
        {
            return await inventory.AddItemAsync(part).ConfigureAwait(false);
        }

        foreach (var slot in inventory.FreeSlots.ToList())
        {
            if (!await inventory.AddItemAsync(slot, part).ConfigureAwait(false))
            {
                continue;
            }

            if (inventory.CheckInvSpace(keepRoomFor) is not null)
            {
                return true;
            }

            await inventory.RemoveItemAsync(part).ConfigureAwait(false);
        }

        return false;
    }
}
