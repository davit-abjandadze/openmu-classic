// <copyright file="SplitJewelStackAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Items;

using MUnique.OpenMU.GameLogic.Views.Inventory;

/// <summary>
/// Action to take one jewel off a stack.
/// </summary>
public class SplitJewelStackAction
{
    /// <summary>
    /// Takes one jewel off the stack and puts it into a free slot of the inventory.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="slot">The slot of the stack in the inventory.</param>
    public async ValueTask SplitAsync(Player player, byte slot)
    {
        var isInventoryFull = await player.RunPersistenceExclusiveAsync(async () =>
        {
            if (player.PlayerState.CurrentState != PlayerState.EnteredWorld
                || player.BackupInventory is not null
                || player.Inventory?.GetItem(slot) is not { } stack
                || !stack.IsStackableJewel()
                || stack.GetPieces() < 2)
            {
                return false;
            }

            return await player.TrySplitJewelStackAsync(stack, 1).ConfigureAwait(false) is null;
        }).ConfigureAwait(false);

        if (isInventoryFull)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.InventoryNotEnoughSpace)).ConfigureAwait(false);
        }
    }
}
