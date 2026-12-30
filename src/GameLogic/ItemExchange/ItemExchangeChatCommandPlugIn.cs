// <copyright file="ItemExchangeChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.ItemExchange;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.Views.Inventory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Exchanges excellent items of the inventory for a chosen excellent item, in two ways which follow the same rules
/// (see <see cref="ItemExchangeConfiguration.Accepts"/>):
/// the Exchange window of the client, where the player chooses the items, and this chat command for the clients without the window.
/// "/exchange dragon armor" shows which items would be exchanged, "/exchange dragon armor yes" exchanges them.
/// The new item is +0 with one excellent option (with a chance of two or three), a chance of luck and a random additional option.
/// Equipped items are never exchanged.
/// </summary>
[Guid("9A2D6E15-3C4B-4F7A-8D61-5B0E2C9F7A01")]
[PlugIn]
[Display(Name = "Chat command: /exchange", Description = "Exchanges excellent items for a chosen set piece or weapon, in the Exchange window or by the chat: '/exchange dragon armor' shows the items, '/exchange dragon armor yes' exchanges them.")]
[ChatCommandHelp(Command)]
public class ItemExchangeChatCommandPlugIn : IChatCommandPlugIn, ISupportCustomConfiguration<ItemExchangeConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    private const string Command = "/exchange";
    private const string ConfirmWord = "yes";
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, ExchangeSnapshot> _windows = new();

    /// <inheritdoc />
    public string Key => Command;

    /// <inheritdoc />
    public CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    public ItemExchangeConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    public object CreateDefaultConfig() => new ItemExchangeConfiguration();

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
                var targets = string.Join(", ", tierOfList.TargetItems);
                await (tierOfList.BoxOfKundunLevel > 0
                    ? player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangeKundunTierItems), tierOfList.BoxOfKundunLevel, targets)
                    : player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangeTierItems), tierOfList.GetDropLevelText(), targets)).ConfigureAwait(false);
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

        var items = SelectItems(player, configuration, target);
        if (items.Count < configuration.RequiredItems)
        {
            await (tier.BoxOfKundunLevel == 0
                ? player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangeNotEnoughItems), configuration.RequiredItems, tier.GetDropLevelText(), items.Count)
                : player.ShowLocalizedBlueMessageAsync(
                    ItemExchangeConfiguration.IsWeapon(target) ? nameof(PlayerMessage.ItemExchangeNotEnoughKundunWeapons) : nameof(PlayerMessage.ItemExchangeNotEnoughKundunItems),
                    configuration.RequiredItems,
                    tier.BoxOfKundunLevel,
                    items.Count)).ConfigureAwait(false);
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

        await player.RunPersistenceExclusiveAsync(async () =>
        {
            if (player.BackupInventory is not null)
            {
                // Cancelling the trade or crafting would bring back the items which are taken here.
                await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangeDuringTrade)).ConfigureAwait(false);
                return;
            }

            if (items.Any(item => !ReferenceEquals(player.Inventory?.GetItem(item.ItemSlot), item)))
            {
                // An item left the inventory while this exchange waited for its turn, e.g. by an exchange in the window.
                return;
            }

            await ExchangeAsync(player, configuration, items, target, targetDisplayName).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    /// <summary>Issues a new single-use inventory view, invalidating any previous selection.</summary>
    /// <param name="player">The owner of this inventory.</param>
    /// <returns>The single-use view.</returns>
    public ExchangeSnapshot Open(Player player)
    {
        var snapshot = new ExchangeSnapshot(player, this.Configuration ??= new ItemExchangeConfiguration());
        this._windows.AddOrUpdate(player, snapshot);
        return snapshot;
    }

    /// <summary>Consumes exactly the requested instances from the player's last inventory view.</summary>
    /// <param name="player">The player making the request.</param>
    /// <param name="token">Their current snapshot identifier.</param>
    /// <param name="targetIndex">Index into the ordered targets.</param>
    /// <param name="slots">Original inventory slots selected by the player.</param>
    /// <returns>The received item, or null if the exchange was not completed.</returns>
    public ValueTask<Item?> ConfirmAsync(Player player, Guid token, ushort targetIndex, byte[] slots)
        => player.RunPersistenceExclusiveAsync<Item?>(async () =>
        {
            if (!this._windows.TryGetValue(player, out var snapshot) || snapshot.Token != token)
            {
                return null;
            }

            this._windows.Remove(player);
            if (this.Configuration is not { } configuration || targetIndex >= snapshot.Targets.Count
                || player.Inventory is null || player.BackupInventory is not null || player.DuelRoom is { RestrictAssistance: true })
            {
                return null;
            }

            var target = snapshot.Targets[targetIndex];
            if (!target.IsActive || !player.GameContext.Configuration.Items.Contains(target)
                || snapshot.Resolve(player.Inventory, slots, target, configuration) is not { } items)
            {
                return null;
            }

            return await ExchangeAsync(player, configuration, items, target, target.Name.GetTranslation(player.Culture)).ConfigureAwait(false);
        });

    /// <summary>
    /// Selects the items of the inventory which the chat command would exchange: not equipped excellent items which can be given in for the target, the cheapest first.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="configuration">The configuration.</param>
    /// <param name="target">The item which the player wants.</param>
    /// <returns>The selected items. If there are not enough, less than <see cref="ItemExchangeConfiguration.RequiredItems"/>.</returns>
    /// <remarks>
    /// The items of the Boxes of Kundun come last. Among them, the weapons come after the armor, because only they can be given in for another weapon.
    /// </remarks>
    internal static IReadOnlyList<Item> SelectItems(Player player, ItemExchangeConfiguration configuration, ItemDefinition target)
    {
        return (player.Inventory?.Items ?? [])
            .Where(item => ExchangeSnapshot.IsInput(item) && configuration.Accepts(target, item.Definition!))
            .Select(item => (Item: item, BoxLevel: configuration.GetBoxOfKundunLevel(item.Definition!)))
            .OrderBy(input => input.BoxLevel)
            .ThenBy(input => input.BoxLevel > 0 && ItemExchangeConfiguration.IsWeapon(input.Item.Definition!))
            .ThenBy(input => input.Item.Definition!.DropLevel)
            .ThenBy(input => input.Item.ItemOptions.Count)
            .Take(configuration.RequiredItems)
            .Select(input => input.Item)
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
        var optionCount = Rand.NextRandomBool(configuration.ThreeOptionsChance)
            ? 3
            : Rand.NextRandomBool(configuration.TwoOptionsChance) ? 2 : 1;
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

    private static async ValueTask<Item?> ExchangeAsync(Player player, ItemExchangeConfiguration configuration, IReadOnlyList<Item> items, ItemDefinition target, string? targetDisplayName)
    {
        var inventory = player.Inventory!;
        var reward = player.PersistenceContext.CreateNew<Item>();
        reward.Definition = target;
        reward.Level = 0;
        reward.Durability = target.Durability;
        AddRandomOptions(reward, configuration, () => player.PersistenceContext.CreateNew<ItemOptionLink>());
        var removed = new List<(Item Item, byte Slot)>();
        var placed = false;
        try
        {
            foreach (var item in items)
            {
                var slot = item.ItemSlot;
                await inventory.RemoveItemAsync(item).ConfigureAwait(false);
                removed.Add((item, slot));
            }

            placed = await inventory.AddItemAsync(reward).ConfigureAwait(false);
        }
        finally
        {
            if (!placed)
            {
                foreach (var (item, slot) in removed)
                {
                    await inventory.AddItemAsync(slot, item).ConfigureAwait(false);
                }

                await player.PersistenceContext.DeleteAsync(reward).ConfigureAwait(false);
            }
        }

        if (!placed)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangeNoPlace), targetDisplayName).ConfigureAwait(false);
            return null;
        }

        foreach (var (item, slot) in removed)
        {
            await player.PersistenceContext.DeleteAsync(item).ConfigureAwait(false);
            player.GameContext.PlugInManager.GetPlugInPoint<IItemDestroyedPlugIn>()?.ItemDestroyed(item);
        }

        if (!await player.SaveProgressAsync().ConfigureAwait(false))
        {
            player.Logger.LogError("Failed to persist exchange for {Player}.", player);
            await player.DisconnectAsync().ConfigureAwait(false);
            return null;
        }

        foreach (var (_, slot) in removed)
        {
            await player.InvokeViewPlugInAsync<IItemRemovedPlugIn>(p => p.RemoveItemAsync(slot)).ConfigureAwait(false);
        }

        await player.InvokeViewPlugInAsync<IItemAppearPlugIn>(p => p.ItemAppearAsync(reward)).ConfigureAwait(false);
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.ItemExchangeDone), targetDisplayName).ConfigureAwait(false);
        return reward;
    }
}
