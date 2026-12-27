// <copyright file="MedalItems.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.MiniGames.Medals;

using MUnique.OpenMU.GameLogic.Views.Inventory;

/// <summary>
/// The silver medal item (Box of Luck +5), which drops e.g. from bosses and is given for the results of the Devil Square and the Blood Castle.
/// It pays at the <see cref="MedalMerchantPlugIn"/>, like the silver medals of the <see cref="MedalStats"/> of a character.
/// </summary>
public static class MedalItems
{
    /// <summary>
    /// The group of the Box of Luck, whose levels are the medals.
    /// </summary>
    public const byte Group = DataModel.ItemExtensions.SilverMedalGroup;

    /// <summary>
    /// The number of the Box of Luck, whose levels are the medals.
    /// </summary>
    public const short Number = DataModel.ItemExtensions.SilverMedalNumber;

    /// <summary>
    /// The level of the Box of Luck which is the Silver Medal.
    /// </summary>
    public const byte SilverMedalLevel = DataModel.ItemExtensions.SilverMedalLevel;

    /// <summary>
    /// Awards silver medals to the player, e.g. for winning an event, and tells the player about it.
    /// The silver medals are put into the inventory as items; the ones which don't fit are added to the
    /// <see cref="MedalStats.SilverMedals"/> of the character, which pay at the merchant as well.
    /// The progress of the player isn't saved.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="silver">The number of silver medals.</param>
    /// <returns>The task.</returns>
    public static async ValueTask AwardSilverAsync(Player player, int silver)
    {
        if (silver <= 0 || player.Attributes is not { } attributes)
        {
            return;
        }

        var credited = silver - await TryGiveSilverAsync(player, silver).ConfigureAwait(false);
        attributes[MedalStats.SilverMedals] += credited;

        var total = (int)attributes[MedalStats.SilverMedals] + CountSilver(player);
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.MedalsAwarded), silver, total).ConfigureAwait(false);
        if (credited > 0)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.MedalsCreditedInventoryFull), credited).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Counts the silver medals in the inventory of the player. A stack counts with all of its pieces.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The number of silver medals.</returns>
    public static int CountSilver(Player player)
        => player.Inventory?.Items.Where(IsSilverMedal).Sum(GetPieces) ?? 0;

    /// <summary>
    /// Removes silver medals from the inventory of the player, without adding them to the medals of the character.
    /// The smallest stacks are used first, and a stack is only removed when all of its pieces are used.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="count">The number of silver medals to remove.</param>
    /// <param name="onRemoved">An action which is executed within the persistence lock, after the medals were removed.</param>
    /// <returns><c>true</c>, if the player had enough silver medals and they were removed.</returns>
    public static async ValueTask<bool> TryRemoveSilverAsync(Player player, int count, Action onRemoved)
    {
        var stacks = player.Inventory?.Items.Where(IsSilverMedal).OrderBy(GetPieces).ToList() ?? [];
        if (stacks.Sum(GetPieces) < count)
        {
            return false;
        }

        var removed = new List<Item>();
        Item? reduced = null;
        await player.RunPersistenceExclusiveAsync(async () =>
        {
            var remaining = count;
            foreach (var stack in stacks)
            {
                if (remaining <= 0)
                {
                    break;
                }

                var pieces = GetPieces(stack);
                if (pieces > remaining)
                {
                    stack.Durability -= remaining;
                    reduced = stack;
                    break;
                }

                await player.Inventory!.RemoveItemAsync(stack).ConfigureAwait(false);
                await player.PersistenceContext.DeleteAsync(stack).ConfigureAwait(false);
                removed.Add(stack);
                remaining -= pieces;
            }

            onRemoved();
        }).ConfigureAwait(false);

        foreach (var medal in removed)
        {
            await player.InvokeViewPlugInAsync<IItemRemovedPlugIn>(p => p.RemoveItemAsync(medal.ItemSlot)).ConfigureAwait(false);
        }

        if (reduced is not null)
        {
            await player.InvokeViewPlugInAsync<IItemDurabilityChangedPlugIn>(p => p.ItemDurabilityChangedAsync(reduced, false)).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>
    /// Determines whether the item is a silver medal item in the inventory, not equipped and not in the personal store.
    /// Silver medals can't be dropped to the floor.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns><c>true</c>, if it's a silver medal.</returns>
    internal static bool IsSilverMedal(Item item)
        => item.IsSilverMedal()
           && item.ItemSlot > InventoryConstants.LastEquippableItemSlotIndex
           && item.ItemSlot < InventoryConstants.FirstStoreItemSlotIndex;

    private static int GetPieces(Item item) => Math.Max(1, (int)item.Durability);

    /// <summary>
    /// Puts silver medals into the inventory of the player: first onto the stacks which are already there,
    /// the rest as a new stack, as long as there is free space.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="count">The number of silver medals to give.</param>
    /// <returns>The number of silver medals which were put into the inventory.</returns>
    private static async ValueTask<int> TryGiveSilverAsync(Player player, int count)
    {
        if (RewardItems.FindDefinition(player, Group, Number) is not { } definition)
        {
            return 0;
        }

        var given = await FillStacksAsync(player, count).ConfigureAwait(false);
        while (given < count)
        {
            var pieces = 0;
            if (await RewardItems.TryGiveAsync(player, definition, SilverMedalLevel, configure: item => item.Durability = pieces = Math.Min(count - given, item.GetMaximumStackSize())).ConfigureAwait(false) is null)
            {
                break;
            }

            given += pieces;
        }

        return given;
    }

    /// <summary>
    /// Adds silver medals to the stacks which are already in the inventory of the player.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="count">The number of silver medals to add.</param>
    /// <returns>The number of silver medals which were added.</returns>
    private static async ValueTask<int> FillStacksAsync(Player player, int count)
    {
        var added = 0;
        var changed = new List<Item>();
        await player.RunPersistenceExclusiveAsync(() =>
        {
            if (player.BackupInventory is not null)
            {
                // The player is trading or crafting. A traded stack is saved before, so the added pieces would be lost.
                return ValueTask.CompletedTask;
            }

            foreach (var stack in player.Inventory?.Items.Where(IsSilverMedal).ToList() ?? [])
            {
                var pieces = Math.Min(count - added, stack.GetMaximumStackSize() - GetPieces(stack));
                if (pieces > 0)
                {
                    stack.Durability = GetPieces(stack) + pieces;
                    added += pieces;
                    changed.Add(stack);
                }
            }

            return ValueTask.CompletedTask;
        }).ConfigureAwait(false);

        foreach (var stack in changed)
        {
            await player.InvokeViewPlugInAsync<IItemDurabilityChangedPlugIn>(p => p.ItemDurabilityChangedAsync(stack, false)).ConfigureAwait(false);
        }

        return added;
    }
}
