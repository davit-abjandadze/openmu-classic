// <copyright file="MagicBackpackConsumeHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.ItemConsumeActions;

using System.Runtime.InteropServices;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Consume handler for the Magic Backpack, which unlocks one more inventory extension of the character,
/// up to the number which the client supports.
/// </summary>
/// <remarks>
/// The client learns the number of inventory extensions and the server builds the inventory when
/// the character enters the world, so the new extension can be used after selecting the character again.
/// </remarks>
[Guid("6C3B8E1F-2A47-4D95-B0E6-91F4C7A25D38")]
[PlugIn]
[Display(Name = nameof(PlugInResources.MagicBackpackConsumeHandlerPlugIn_Name), Description = nameof(PlugInResources.MagicBackpackConsumeHandlerPlugIn_Description), ResourceType = typeof(PlugInResources))]
public class MagicBackpackConsumeHandlerPlugIn : BaseConsumeHandlerPlugIn
{
    /// <inheritdoc />
    public override ItemIdentifier Key => ItemConstants.MagicBackpack;

    /// <inheritdoc />
    public override async ValueTask<bool> ConsumeItemAsync(Player player, Item item, Item? targetItem, FruitUsage fruitUsage)
    {
        if (!this.CheckPreconditions(player, item)
            || player.SelectedCharacter is not { } character)
        {
            return false;
        }

        if (character.InventoryExtensions >= InventoryConstants.MaximumNumberOfExtensions)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.InventoryAlreadyFullyExtended)).ConfigureAwait(false);
            return false;
        }

        await this.ConsumeSourceItemAsync(player, item).ConfigureAwait(false);
        character.InventoryExtensions++;
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.CashShopInventoryExtended)).ConfigureAwait(false);
        return true;
    }
}
