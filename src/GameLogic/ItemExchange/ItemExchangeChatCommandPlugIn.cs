// <copyright file="ItemExchangeChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.ItemExchange;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// The chat command which exchanges a number of excellent items for a chosen item:
/// "/exchange dragon armor" shows which items would be exchanged, "/exchange dragon armor yes" exchanges them.
/// The items are grouped in tiers by drop level: an item of a tier is exchanged for excellent items of the drop levels of that tier or higher, never lower.
/// The new item is +0 with one excellent option (with a chance of two or three), a chance of luck and a random additional option.
/// Equipped items are never exchanged.
/// </summary>
[Guid("9A2D6E15-3C4B-4F7A-8D61-5B0E2C9F7A01")]
[PlugIn]
[Display(Name = "Chat command: /exchange", Description = "Exchanges excellent items of the drop level tier of a chosen set piece or weapon, or higher, for it: '/exchange dragon armor' shows the items, '/exchange dragon armor yes' exchanges them.")]
[ChatCommandHelp(Command)]
public class ItemExchangeChatCommandPlugIn : IChatCommandPlugIn, ISupportCustomConfiguration<ItemExchangeConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    private const string Command = "/exchange";
    private const string ConfirmWord = "yes";

    /// <inheritdoc />
    public string Key => Command;

    /// <inheritdoc />
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    public ItemExchangeConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    public object CreateDefaultConfig() => new ItemExchangeConfiguration();

    /// <summary>
    /// Selects the items of the inventory which would be exchanged: not equipped excellent items of the drop levels of the tier or higher, the cheapest first.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="configuration">The configuration.</param>
    /// <param name="tier">The tier of the item which the player wants.</param>
    /// <returns>The selected items. If there are not enough, less than <see cref="ItemExchangeConfiguration.RequiredItems"/>.</returns>
    internal static IReadOnlyList<Item> SelectItems(Player player, ItemExchangeConfiguration configuration, ItemExchangeConfiguration.ItemExchangeTier tier)
    {
        return (player.Inventory?.Items ?? [])
            .Where(item => item.ItemSlot > InventoryConstants.LastEquippableItemSlotIndex
                           && item.ItemSlot < InventoryConstants.FirstStoreItemSlotIndex
                           && item.Definition is { } definition
                           && tier.Accepts(definition.DropLevel)
                           && item.IsExcellent())
            .OrderBy(item => item.Definition!.DropLevel)
            .ThenBy(item => item.ItemOptions.Count)
            .Take(configuration.RequiredItems)
            .ToList();
    }

    /// <summary>
    /// Adds the random options to the new item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="configuration">The configuration.</param>
    /// <param name="createOptionLink">The function which creates a new option link.</param>
    internal static void AddRandomOptions(Item item, ItemExchangeConfiguration configuration, Func<ItemOptionLink> createOptionLink)
    {
        var definition = item.Definition!;
        var excellentOptions = definition.PossibleItemOptions
            .SelectMany(o => o.PossibleOptions)
            .Where(o => object.Equals(o.OptionType, ItemOptionTypes.Excellent))
            .ToList();
        var optionCount = Rand.NextRandomBool(configuration.ThreeOptionsChance) ? 3
            : Rand.NextRandomBool(configuration.TwoOptionsChance) ? 2
            : 1;
        foreach (var excellentOption in excellentOptions.OrderBy(_ => Rand.NextInt(0, 1000)).Take(optionCount))
        {
            var link = createOptionLink();
            link.ItemOption = excellentOption;
            item.ItemOptions.Add(link);
        }

        if (Rand.NextRandomBool(configuration.LuckChance)
            && definition.PossibleItemOptions.SelectMany(o => o.PossibleOptions).FirstOrDefault(o => object.Equals(o.OptionType, ItemOptionTypes.Luck)) is { } luck)
        {
            var link = createOptionLink();
            link.ItemOption = luck;
            item.ItemOptions.Add(link);
        }

        var optionLevel = Rand.NextInt(0, Math.Max(0, configuration.MaximumOptionLevel) + 1);
        if (optionLevel > 0
            && definition.PossibleItemOptions.SelectMany(o => o.PossibleOptions).FirstOrDefault(o => object.Equals(o.OptionType, ItemOptionTypes.Option)) is { } option)
        {
            var link = createOptionLink();
            link.ItemOption = option;
            link.Level = optionLevel;
            item.ItemOptions.Add(link);
        }
    }

    /// <inheritdoc />
    public async ValueTask HandleCommandAsync(Player player, string command)
    {
        var configuration = this.Configuration ??= new ItemExchangeConfiguration();
        var argument = command.Length > Command.Length ? command[Command.Length..].Trim() : string.Empty;
        var confirmed = argument.EndsWith(" " + ConfirmWord, StringComparison.OrdinalIgnoreCase);
        if (confirmed)
        {
            argument = argument[..^(ConfirmWord.Length + 1)].Trim();
        }

        if (argument.Length == 0)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangeUsage), configuration.RequiredItems).ConfigureAwait(false);
            foreach (var tierOfList in configuration.Tiers)
            {
                await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangeTierItems), tierOfList.GetDropLevelText(), string.Join(", ", tierOfList.TargetItems)).ConfigureAwait(false);
            }

            return;
        }

        var tier = configuration.FindTier(argument);
        var target = tier is null
            ? null
            : player.GameContext.Configuration.Items.FirstOrDefault(i => i.IsActive && string.Equals(i.Name.ValueInNeutralLanguage, argument, StringComparison.OrdinalIgnoreCase));
        if (tier is null || target is null)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangeUnknownTarget), argument).ConfigureAwait(false);
            return;
        }

        var items = SelectItems(player, configuration, tier);
        if (items.Count < configuration.RequiredItems)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangeNotEnoughItems), configuration.RequiredItems, tier.GetDropLevelText(), items.Count).ConfigureAwait(false);
            return;
        }

        var itemNames = string.Join(", ", items.Select(i => i.Definition!.Name.GetTranslation(player.Culture)));
        var targetDisplayName = target.Name.GetTranslation(player.Culture);
        if (!confirmed)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangePreview), targetDisplayName, items.Count, itemNames).ConfigureAwait(false);
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangeConfirmHint), argument).ConfigureAwait(false);
            return;
        }

        await player.RunPersistenceExclusiveAsync(() => ExchangeAsync(player, configuration, items, target, targetDisplayName)).ConfigureAwait(false);
    }

    private static async ValueTask ExchangeAsync(Player player, ItemExchangeConfiguration configuration, IReadOnlyList<Item> items, ItemDefinition target, string? targetDisplayName)
    {
        if (player.BackupInventory is not null)
        {
            // Cancelling the trade or crafting would bring back the items which are taken here.
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangeDuringTrade)).ConfigureAwait(false);
            return;
        }

        // Several small gaps don't make a place for a big item, so this is checked before anything is taken.
        if (!await HasPlaceWithoutItemsAsync(player.Inventory!, items, target).ConfigureAwait(false))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangeNoPlace), targetDisplayName).ConfigureAwait(false);
            return;
        }

        foreach (var item in items)
        {
            await player.DestroyInventoryItemAsync(item).ConfigureAwait(false);
        }

        var newItem = await RewardItems.TryGiveAsync(
                player,
                target,
                0,
                configure: item => AddRandomOptions(item, configuration, () => player.PersistenceContext.CreateNew<ItemOptionLink>()))
            .ConfigureAwait(false);
        if (newItem is null)
        {
            // Can't happen, because the place was checked before, but just in case.
            player.Logger.LogError("The exchanged item {0} couldn't be added to the inventory of {1}.", target, player);
            return;
        }

        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangeDone), targetDisplayName).ConfigureAwait(false);
        await player.SaveProgressAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Determines whether the wanted item would find a place in the inventory, if the given items weren't there.
    /// </summary>
    private static async ValueTask<bool> HasPlaceWithoutItemsAsync(IStorage inventory, IReadOnlyList<Item> items, ItemDefinition target)
    {
        var slots = items.Select(item => (Item: item, item.ItemSlot)).ToList();
        try
        {
            foreach (var (item, _) in slots)
            {
                await inventory.RemoveItemAsync(item).ConfigureAwait(false);
            }

            return inventory.CheckInvSpace(new TemporaryItem { Definition = target }) is not null;
        }
        finally
        {
            foreach (var (item, slot) in slots)
            {
                await inventory.AddItemAsync(slot, item).ConfigureAwait(false);
            }
        }
    }
}
