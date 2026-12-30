// <copyright file="MarketPayment.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.PlayerShopCurrencies;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// The items of an inventory with which a <see cref="MarketPrice"/> is paid.
/// </summary>
/// <param name="Items">The items, with the number of pieces which are taken from a stack which keeps the others; <c>null</c>, if the whole item is paid.</param>
internal sealed record MarketPayment(IReadOnlyList<(Item Item, int? Pieces)> Items)
{
    /// <summary>
    /// Selects the items for a price.
    /// </summary>
    /// <param name="buyer">The buyer.</param>
    /// <param name="price">The price.</param>
    /// <returns>The payment and <see cref="MarketActionResult.Success"/>; otherwise, the reason why the price can't be paid.</returns>
    /// <remarks>
    /// Stacks are split when needed. Bundles of jewels count with their pieces, but they're never split and there's
    /// no change, like in the personal store.
    /// </remarks>
    public static (MarketPayment? Payment, MarketActionResult Result) Select(Player buyer, MarketPrice price)
    {
        var items = new List<(Item Item, int? Pieces)>();
        foreach (var (currency, amount) in price.Parts)
        {
            var single = GetInventoryItems(buyer).Where(item => currency.Matches(item) && item.Definition!.IsTradable).ToList();
            if (single.Any(item => item.IsStackable() && !item.IsStackableJewel()))
            {
                if (single.Sum(GetPieces) < amount)
                {
                    return (null, MarketActionResult.LackOfCurrency);
                }

                items.AddRange(SelectStacks(single, amount));
                continue;
            }

            // The jewels have bundles, which are other items. The other currencies don't.
            var rows = currency.Level == 0
                ? ItemShopCurrencyExchange.GetPaymentRows(buyer, FindDefinition(buyer, currency))
                    .Where(row => row.Item.ItemSlot < InventoryConstants.FirstStoreItemSlotIndex)
                    .ToList()
                : single.Select(item => (Item: item, Pieces: 1)).ToList();
            if (rows.Sum(row => row.Pieces) < amount)
            {
                return (null, MarketActionResult.LackOfCurrency);
            }

            if (ItemShopCurrencyExchange.SelectRowsAndPart(rows, amount) is not var (selected, part))
            {
                return (null, MarketActionResult.ExactAmountNeeded);
            }

            items.AddRange(selected.Select(row => (row.Item, (int?)null)));
            if (part is { } partOfStack)
            {
                items.Add((partOfStack.Item, partOfStack.Pieces));
            }
        }

        return (new MarketPayment(items), MarketActionResult.Success);
    }

    /// <summary>
    /// Gets the items of the inventory of a player, without the equipped ones and the ones in the personal store.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The items.</returns>
    internal static IEnumerable<Item> GetInventoryItems(Player player)
        => player.Inventory?.Items.Where(item => item.ItemSlot >= InventoryConstants.EquippableSlotsCount && item.ItemSlot < InventoryConstants.FirstStoreItemSlotIndex) ?? [];

    private static ItemDefinition? FindDefinition(Player player, MarketCurrency currency)
        => player.GameContext.Configuration.Items.FirstOrDefault(item => item.Group == currency.Group && item.Number == currency.Number);

    private static int GetPieces(Item item) => Math.Max(1, (int)item.Durability);

    /// <summary>
    /// Selects the smallest stacks first, so that the fewest are left.
    /// </summary>
    private static IEnumerable<(Item Item, int? Pieces)> SelectStacks(IEnumerable<Item> stacks, int amount)
    {
        foreach (var stack in stacks.OrderBy(GetPieces))
        {
            if (amount == 0)
            {
                yield break;
            }

            var pieces = GetPieces(stack);
            yield return (stack, pieces > amount ? amount : null);
            amount -= Math.Min(amount, pieces);
        }
    }
}
