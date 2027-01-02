// <copyright file="BotAmmunitionHandler.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Bots;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.Offline;

/// <summary>
/// Keeps the quiver of an archer bot filled. The bot pays for its arrows like a player; only the walk to the
/// merchant is left out.
/// </summary>
internal static class BotAmmunitionHandler
{
    /// <summary>The number of arrows below which the bot buys a new stack.</summary>
    private const int RefillBelow = 10;

    /// <summary>The item group of the bows, which contains the arrows, too.</summary>
    private const byte BowGroup = 4;

    /// <summary>The item number of the arrows within <see cref="BowGroup"/>.</summary>
    private const short ArrowsNumber = 15;

    private static readonly ItemPriceCalculator PriceCalculator = new();

    /// <summary>
    /// Buys a stack of arrows for the price of the merchants, if the bot wears a bow and its arrows run out. Without
    /// the zen for them it gets none. Must run on the tick of the MU Helper (see <see cref="OfflinePlayer.PendingBotActions"/>),
    /// because equipped arrows mount item power-ups.
    /// </summary>
    /// <param name="player">The bot player.</param>
    public static async ValueTask EnsureAmmunitionAsync(OfflinePlayer player)
    {
        if (player.Inventory is not { } inventory)
        {
            return;
        }

        if (inventory.EquippedAmmunitionItem is { Definition: { } equippedDefinition } equipped)
        {
            if (equipped.Durability < RefillBelow && TryPay(player, equippedDefinition))
            {
                equipped.Durability = GetStackSize(equippedDefinition);
            }

            return;
        }

        // An empty stack gets destroyed, so the other hand of the bow is free.
        if (inventory.EquippedItems.FirstOrDefault(i => i.Definition is { Group: BowGroup, IsAmmunition: false }) is not { } bow
            || player.GameContext.Configuration.Items.FirstOrDefault(d => d is { Group: BowGroup, Number: ArrowsNumber }) is not { } arrows)
        {
            return;
        }

        var targetSlot = bow.ItemSlot == InventoryConstants.RightHandSlot
            ? InventoryConstants.LeftHandSlot
            : InventoryConstants.RightHandSlot;
        if (inventory.GetItem(targetSlot) is not null || !TryPay(player, arrows))
        {
            return;
        }

        var item = player.PersistenceContext.CreateNew<Item>();
        item.Definition = arrows;
        item.Durability = GetStackSize(arrows);
        if (!await inventory.AddItemAsync(targetSlot, item).ConfigureAwait(false))
        {
            await player.PersistenceContext.DeleteAsync(item).ConfigureAwait(false);
        }
    }

    private static byte GetStackSize(ItemDefinition definition) => Math.Max((byte)1, definition.Durability);

    private static bool TryPay(OfflinePlayer player, ItemDefinition definition)
    {
        var price = PriceCalculator.CalculateFinalBuyingPrice(new TemporaryItem { Definition = definition, Durability = GetStackSize(definition) });
        return price <= player.Money && player.TryRemoveMoney((int)price);
    }
}
