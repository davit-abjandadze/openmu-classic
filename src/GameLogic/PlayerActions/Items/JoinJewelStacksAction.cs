// <copyright file="JoinJewelStacksAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Items;

/// <summary>
/// Action to join all jewels in the inventory to stacks.
/// </summary>
public class JoinJewelStacksAction
{
    /// <summary>
    /// Joins the jewels of the same kind in the inventory of the player, as if the player moved them onto each other.
    /// </summary>
    /// <param name="player">The player.</param>
    public ValueTask JoinAsync(Player player)
        => player.RunPersistenceExclusiveAsync(async () =>
        {
            // The backup of a trade or a crafting only knows the items and their slots. If that's cancelled, it would bring
            // back the joined jewels, while the other stack keeps them.
            if ((player.PlayerState.CurrentState != PlayerState.EnteredWorld && player.PlayerState.CurrentState != PlayerState.NpcDialogOpened)
                || player.BackupInventory is not null)
            {
                return;
            }

            await player.JoinJewelStacksAsync().ConfigureAwait(false);
        });
}
