// <copyright file="OlympiadRewards.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using MUnique.OpenMU.GameLogic.Administration;
using MUnique.OpenMU.GameLogic.Views.Inventory;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using Nito.AsyncEx;

/// <summary>
/// Hands out the rewards of a title week and takes the lent weapon back when the title ends.
/// </summary>
/// <remarks>
/// The ledger lives next to the season results and is shared by all channels of the process,
/// so that a hero who changes the channel isn't rewarded twice.
/// Lock order: <see cref="_lock"/> is taken before the persistence lock of a player, never inside it.
/// </remarks>
internal sealed class OlympiadRewards
{
    private static readonly ConcurrentDictionary<string, OlympiadRewards> Ledgers = new(StringComparer.OrdinalIgnoreCase);

    private readonly AsyncLock _lock = new();
    private readonly string _path;
    private readonly ConcurrentDictionary<(Guid Character, DateOnly Monday), Grant> _grants = new();
    private readonly ConcurrentDictionary<Guid, Guid> _weapons = new();
    private volatile bool _loaded;

    /// <summary>
    /// Gets or sets the function which saves the progress of a player after a reward; tests replace it to let the save fail.
    /// </summary>
    internal Func<Player, ValueTask<bool>> SaveProgress { get; set; } = player => player.SaveProgressAsync();

    private OlympiadRewards(string path)
    {
        this._path = path;
    }

    /// <summary>Gets the ledger of the configured event.</summary>
    /// <param name="rules">The event rules.</param>
    internal static OlympiadRewards Get(OlympiadConfiguration rules)
        => Ledgers.GetOrAdd(Path.GetFullPath(Path.Combine(rules.DirectoryPath, $"rewards-{rules.HostServerId}.json")), path => new OlympiadRewards(path));

    /// <summary>Checks whether the item is a weapon lent to a hero.</summary>
    /// <param name="item">The item.</param>
    internal bool IsWeapon(Item item) => !this._weapons.IsEmpty && this._weapons.ContainsKey(item.GetId());

    /// <summary>Checks whether the player wears a weapon lent to a hero.</summary>
    /// <param name="player">The player.</param>
    internal bool WearsWeapon(Player player)
        => !this._weapons.IsEmpty && player.Inventory is { } inventory
            && inventory.Items.Any(i => i.ItemSlot <= InventoryConstants.LastEquippableItemSlotIndex && this.IsWeapon(i));

    /// <summary>Takes back expired weapons and hands out the missing rewards of the current hero.</summary>
    /// <param name="player">The player.</param>
    /// <param name="monday">The current title week.</param>
    /// <param name="hero">Whether the player holds a title in this week.</param>
    /// <param name="rules">The event rules.</param>
    internal async ValueTask SettleAsync(Player player, DateOnly monday, bool hero, OlympiadConfiguration rules)
    {
        if (player.SelectedCharacter is not { } character || player.Inventory is null || player.IsTemplatePlayer)
        {
            return;
        }

        if (!this._loaded)
        {
            await this.LoadAsync().ConfigureAwait(false);
        }

        var key = (character.Id, monday);
        this._grants.TryGetValue(key, out var grant);
        var keep = hero ? grant?.Weapon : null;

        // A weapon handed out with other rules, e.g. before its options were configured, is exchanged.
        var outdated = keep is { } kept && player.Inventory.Items.FirstOrDefault(i => i.GetId() == kept) is { } current
            && (CreateWeapon(player, rules) is not { } template || !Matches(current, template));
        await this.TakeBackAsync(player, outdated ? null : keep, !outdated, hero ? null : grant).ConfigureAwait(false);
        if (!hero || (!outdated && grant is not null && grant.Boxes >= rules.HeroBoxCount && grant.Weapon is not null))
        {
            return;
        }

        bool complete;
        using (await this._lock.LockAsync().ConfigureAwait(false))
        {
            var before = this._grants.GetValueOrDefault(key);
            var after = before ?? new Grant(character.Id, monday, 0, null);
            var given = new List<Item>();
            if (outdated && after.Weapon == keep)
            {
                after = after with { Weapon = null };
            }

            // The state without the items of this attempt: an exchanged weapon is already taken back and saved.
            var start = after;

            if (RewardItems.FindDefinition(player, rules.HeroBox.ItemGroup, rules.HeroBox.ItemNumber) is { } box)
            {
                while (after.Boxes < rules.HeroBoxCount && await RewardItems.TryGiveAsync(player, box, rules.HeroBox.ItemLevel).ConfigureAwait(false) is { } givenBox)
                {
                    given.Add(givenBox);
                    after = after with { Boxes = after.Boxes + 1 };
                }
            }
            else
            {
                // Nothing to give, so it's not retried on every map change.
                after = after with { Boxes = rules.HeroBoxCount };
            }

            if (after.Weapon is null)
            {
                if (CreateWeapon(player, rules) is not { } weapon)
                {
                    after = after with { Weapon = Guid.Empty };
                }
                else if (await RewardItems.TryGiveAsync(player, weapon.Definition!, weapon.Level, configure: i => ApplyTemplate(i, weapon)).ConfigureAwait(false) is { } item)
                {
                    given.Add(item);
                    after = after with { Weapon = item.GetId() };
                    this._weapons[item.GetId()] = character.Id;
                }
            }

            complete = after.Boxes >= rules.HeroBoxCount && after.Weapon is not null;
            if (after != before)
            {
                // The ledger is written first: a crash before the character is saved loses the reward instead of duplicating the weapon.
                this._grants[key] = after;
                await this.SaveAsync().ConfigureAwait(false);
                if (await this.TrySaveAsync(player).ConfigureAwait(false))
                {
                    await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyReward)).ConfigureAwait(false);
                }
                else
                {
                    // The character wasn't saved, so the reward is taken back and the ledger reset: it's given again
                    // at the next attempt instead of being lost when the server stops before the next save.
                    player.Logger.LogError("The Olympiad hero reward of {Character} couldn't be saved; it's taken back and given again later.", character.Name);
                    await this.UndoAsync(player, given).ConfigureAwait(false);
                    if (before is null && start == new Grant(character.Id, monday, 0, null))
                    {
                        this._grants.TryRemove(key, out _);
                    }
                    else
                    {
                        this._grants[key] = start;
                    }

                    await this.SaveAsync().ConfigureAwait(false);
                    complete = false;
                }
            }
        }

        if (!complete)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyRewardPending)).ConfigureAwait(false);
        }
    }

    /// <summary>Saves the progress of the player, and returns <c>false</c> if it failed, also by an exception.</summary>
    private async ValueTask<bool> TrySaveAsync(Player player)
    {
        try
        {
            return await this.SaveProgress(player).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            player.Logger.LogError(ex, "Saving the progress of {Character} failed.", player.SelectedCharacter?.Name);
            return false;
        }
    }

    /// <summary>Removes the items which were just given, but not saved, from the inventory again.</summary>
    private async ValueTask UndoAsync(Player player, IReadOnlyCollection<Item> given)
    {
        if (given.Count == 0)
        {
            return;
        }

        await player.RunPersistenceExclusiveAsync(async () =>
        {
            foreach (var item in given)
            {
                await player.Inventory!.RemoveItemAsync(item).ConfigureAwait(false);
                await player.PersistenceContext.DeleteAsync(item).ConfigureAwait(false);
            }
        }).ConfigureAwait(false);

        foreach (var item in given)
        {
            this._weapons.TryRemove(item.GetId(), out _);
            await player.InvokeViewPlugInAsync<IItemRemovedPlugIn>(p => p.RemoveItemAsync(item.ItemSlot)).ConfigureAwait(false);
        }
    }

    /// <summary>Creates the weapon for the class of the player, with the configured options.</summary>
    private static TemporaryItem? CreateWeapon(Player player, OlympiadConfiguration rules)
    {
        var characterClass = player.SelectedCharacter!.CharacterClass!;
        foreach (var reward in rules.HeroWeapons)
        {
            if (RewardItems.FindDefinition(player, reward.ItemGroup, reward.ItemNumber) is not { } definition
                || !definition.QualifiedCharacters.Contains(characterClass))
            {
                continue;
            }

            // Staffs have no weapon skill, so the skill is only requested where it exists.
            var skill = reward.Skill && definition.Skill is not null;
            var specification = new ItemSpecification(reward.ItemGroup, reward.ItemNumber, reward.ItemLevel, skill, reward.Luck, reward.OptionLevel, reward.ExcellentOptions);
            if (!GameMasterItemFactory.IsValid(definition, specification))
            {
                player.Logger.LogWarning("The Olympiad hero weapon {Specification} isn't possible for its item definition, it's given without options.", specification);
                specification = new ItemSpecification(reward.ItemGroup, reward.ItemNumber, Math.Min(reward.ItemLevel, definition.MaximumItemLevel), skill);
            }

            return GameMasterItemFactory.CreateItem(definition, specification);
        }

        return null;
    }

    private static void ApplyTemplate(Item item, Item template)
    {
        item.AssignValues(template);
        item.Durability = item.GetMaximumDurabilityOfOnePiece();
    }

    private static bool Matches(Item item, Item template)
        => item.Definition == template.Definition && item.Level == template.Level && item.HasSkill == template.HasSkill
            && item.ItemOptions.Select(o => (o.ItemOption?.GetId(), o.Level)).ToHashSet().SetEquals(template.ItemOptions.Select(o => (o.ItemOption?.GetId(), o.Level)));

    private async ValueTask TakeBackAsync(Player player, Guid? keep, bool notify, Grant? retired)
    {
        if (this._weapons.IsEmpty)
        {
            return;
        }

        var expired = player.Inventory!.Items.Where(i => this.IsWeapon(i) && i.GetId() != keep).ToList();
        if (expired.Count == 0)
        {
            return;
        }

        await player.RunPersistenceExclusiveAsync(async () =>
        {
            foreach (var item in expired)
            {
                await player.Inventory!.RemoveItemAsync(item).ConfigureAwait(false);
                await player.PersistenceContext.DeleteAsync(item).ConfigureAwait(false);
            }
        }).ConfigureAwait(false);

        foreach (var item in expired)
        {
            this._weapons.TryRemove(item.GetId(), out _);
            await player.InvokeViewPlugInAsync<IItemRemovedPlugIn>(p => p.RemoveItemAsync(item.ItemSlot)).ConfigureAwait(false);
        }

        var saved = await player.SaveProgressAsync().ConfigureAwait(false);
        if (saved && retired?.Weapon is { } returned && expired.Any(item => item.GetId() == returned))
        {
            // A second appointment this week can lend another weapon, but never repeat the boxes.
            using var guard = await this._lock.LockAsync().ConfigureAwait(false);
            if (this._grants.TryUpdate((retired.Character, retired.Monday), retired with { Weapon = null }, retired))
            {
                await this.SaveAsync().ConfigureAwait(false);
            }
        }

        if (notify)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.OlyWeaponReturned)).ConfigureAwait(false);
        }
    }

    private async ValueTask LoadAsync()
    {
        using var guard = await this._lock.LockAsync().ConfigureAwait(false);
        if (this._loaded)
        {
            return;
        }

        try
        {
            await using var stream = File.OpenRead(this._path);
            foreach (var grant in await JsonSerializer.DeserializeAsync<Grant[]>(stream).ConfigureAwait(false) ?? [])
            {
                this._grants[(grant.Character, grant.Monday)] = grant;
                if (grant.Weapon is { } weapon && weapon != Guid.Empty)
                {
                    this._weapons[weapon] = grant.Character;
                }
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // Nobody was rewarded yet.
        }

        this._loaded = true;
    }

    private async ValueTask SaveAsync()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(this._path)!);
        var grants = this._grants.Values.OrderBy(g => g.Monday).ThenBy(g => g.Character).ToArray();
        await File.WriteAllTextAsync(this._path + ".tmp", JsonSerializer.Serialize(grants)).ConfigureAwait(false);
        File.Move(this._path + ".tmp", this._path, true);
    }

    /// <summary>The rewards a character got for one title week.</summary>
    /// <param name="Character">The character id.</param>
    /// <param name="Monday">The title week.</param>
    /// <param name="Boxes">The number of boxes given so far.</param>
    /// <param name="Weapon">The id of the lent weapon; <see cref="Guid.Empty"/> when the class can't equip any of them.</param>
    internal sealed record Grant(Guid Character, DateOnly Monday, int Boxes, Guid? Weapon);
}
