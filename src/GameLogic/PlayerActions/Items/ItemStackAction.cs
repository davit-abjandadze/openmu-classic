// <copyright file="ItemStackAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Items;

using MUnique.OpenMU.GameLogic.Views.Inventory;

/// <summary>
/// Action to stack items.
/// </summary>
public class ItemStackAction
{
    private const int CombineFeePerTen = 500_000;
    private const int DismantleFee = 1_000_000;

    /// <summary>
    /// Stacks several items to one stacked item.
    /// </summary>
    /// <param name="player">The player that is stacking.</param>
    /// <param name="stackId">The id of the stacking.</param>
    /// <param name="stackSize">The size of the requested stack.</param>
    /// <remarks>
    /// Stackable jewels become the same stack which the player makes by hand. Only the others, which can't be stacked,
    /// become a bundle, which is another item and has to be dismantled before its jewels can be used.
    /// </remarks>
    public async ValueTask StackItemsAsync(Player player, byte stackId, byte stackSize)
    {
        using var loggerScope = player.Logger.BeginScope(this.GetType());
        if (!this.IsCorrectNpcOpened(player))
        {
            return;
        }

        var mix = this.GetJewelMix(stackId, player);
        if (mix is null)
        {
            return;
        }

        if (player.Inventory is null)
        {
            return;
        }

        // A stack which has the requested size already stays as it is, so nobody pays for getting the same stack again.
        var isStackable = mix.SingleJewel?.IsStackableJewel() is true;
        var jewels = player.Inventory.Items
            .Where(item => item.Definition == mix.SingleJewel && !(isStackable && item.GetPieces() == stackSize))
            .ToList();
        if (jewels.Sum(item => item.GetPieces()) >= stackSize)
        {
            // Usually the jewels leave a slot for the new item, but not when they're only a part of a big stack.
            if (jewels.All(item => item.GetPieces() > stackSize) && !player.Inventory.FreeSlots.Any())
            {
                await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.InventoryNotEnoughSpace)).ConfigureAwait(false);
                return;
            }

            var fee = GetCombineFee(stackSize);
            if (!player.TryRemoveMoney(fee))
            {
                await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.NotEnoughMoney)).ConfigureAwait(false);
                return;
            }

            await player.DestroyInventoryPiecesAsync(jewels, stackSize).ConfigureAwait(false);

            var stacked = player.PersistenceContext.CreateNew<Item>();
            stacked.Definition = isStackable ? mix.SingleJewel : mix.MixedJewel;
            stacked.Level = isStackable ? (byte)0 : (byte)((stackSize / 10) - 1);
            stacked.Durability = isStackable ? stackSize : 1;
            await player.Inventory.AddItemAsync(stacked).ConfigureAwait(false);
            await player.InvokeViewPlugInAsync<IItemAppearPlugIn>(p => p.ItemAppearAsync(stacked)).ConfigureAwait(false);
            await player.InvokeViewPlugInAsync<IUpdateMoneyPlugIn>(p => p.UpdateMoneyAsync()).ConfigureAwait(false);
        }
        else
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.YouLackOfJewels)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Unstack the stacked item from the specified slot.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="stackId">The stack identifier.</param>
    /// <param name="slot">The slot.</param>
    public async ValueTask UnstackItemsAsync(Player player, byte stackId, byte slot)
    {
        if (!this.IsCorrectNpcOpened(player))
        {
            await player.DisconnectAsync("item stack request without the NPC").ConfigureAwait(false);
            return;
        }

        var mix = this.GetJewelMix(stackId, player);
        if (mix is null)
        {
            return;
        }

        var stacked = player.Inventory?.GetItem(slot);
        if (stacked is null)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.StackedJewelNotFound)).ConfigureAwait(false);
            return;
        }

        if (stacked.Definition != mix.MixedJewel)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.SelectedItemIsNotStackedJewel)).ConfigureAwait(false);
            return;
        }

        if (!player.TryRemoveMoney(DismantleFee))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.NotEnoughMoney)).ConfigureAwait(false);
            return;
        }

        byte pieces = (byte)((stacked.Level + 1) * 10);

        // Stackable jewels come as one stack, which takes the slot of the bundle.
        var isStackable = mix.SingleJewel?.IsStackableJewel() is true;
        List<byte> freeSlots = isStackable ? [slot] : player.Inventory!.FreeSlots.Take(pieces).ToList();
        if (!isStackable && freeSlots.Count < pieces)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.InventoryNotEnoughSpace)).ConfigureAwait(false);
            return;
        }

        await player.Inventory!.RemoveItemAsync(stacked).ConfigureAwait(false);
        await player.PersistenceContext.DeleteAsync(stacked).ConfigureAwait(false);
        await player.InvokeViewPlugInAsync<IItemRemovedPlugIn>(p => p.RemoveItemAsync(slot)).ConfigureAwait(false);
        foreach (var freeSlot in freeSlots)
        {
            var jewel = player.PersistenceContext.CreateNew<Item>();
            jewel.Definition = mix.SingleJewel;
            jewel.Durability = isStackable ? pieces : 1;
            jewel.ItemSlot = freeSlot;
            await player.Inventory.AddItemAsync(freeSlot, jewel).ConfigureAwait(false);
            await player.InvokeViewPlugInAsync<IItemAppearPlugIn>(p => p.ItemAppearAsync(jewel)).ConfigureAwait(false);
        }

        await player.InvokeViewPlugInAsync<IUpdateMoneyPlugIn>(p => p.UpdateMoneyAsync()).ConfigureAwait(false);
    }

    private static int GetCombineFee(byte stackSize) => (stackSize / 10) * CombineFeePerTen;

    private bool IsCorrectNpcOpened(Player player)
    {
        if (player.OpenedNpc is null || player.OpenedNpc.Definition.NpcWindow != NpcWindow.Lahap)
        {
            player.Logger.LogWarning("Probably Hacker tried to Combine/Dismantle Jewels without talking to Lahap. Dupe Method. Acc: [{accountName}] Character: [{characterName}]", player.Account?.LoginName, player.SelectedCharacter?.Name);
            return false;
        }

        return true;
    }

    private JewelMix? GetJewelMix(byte mixId, Player player)
    {
        var mix = player.GameContext.Configuration.JewelMixes.FirstOrDefault(m => m.Number == mixId);
        if (mix is null)
        {
            player.Logger.LogWarning("Unknown mix type [{mixType}], Player Name: [{characterName}], Account Name: [{accountName}]", mixId, player.SelectedCharacter?.Name, player.Account?.LoginName);
        }

        return mix;
    }
}