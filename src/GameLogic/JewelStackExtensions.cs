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
