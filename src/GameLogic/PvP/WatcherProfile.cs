// <copyright file="WatcherProfile.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using System.Security.Cryptography;
using System.Text.Json.Serialization;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;

/// <summary>The state of a player as the <see cref="PvpWatcher"/> and the <see cref="PveWatcher"/> report it. It doesn't change with the player anymore.</summary>
internal sealed class WatcherProfile
{
    /// <summary>Gets the id of the character, which doesn't leave the server.</summary>
    [JsonIgnore]
    public Guid Character { get; init; }

    /// <summary>Gets the numbers of the active magic effects.</summary>
    [JsonIgnore]
    public short[] EffectIds { get; init; } = [];

    /// <summary>Gets the reported id, which is always the same for a character.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Gets the number of the first class of the class line, e.g. the one of the Dark Knight for a Blade Knight.</summary>
    public int Line { get; init; }

    /// <summary>Gets a value indicating whether the server plays this character.</summary>
    public bool Bot { get; init; }

    /// <summary>Gets the level.</summary>
    public float Level { get; init; }

    /// <summary>Gets the resets.</summary>
    public float Reset { get; init; }

    /// <summary>Gets strength, agility, vitality, energy and leadership.</summary>
    public float[] Build { get; init; } = [];

    /// <summary>Gets the health.</summary>
    public float Hp { get; init; }

    /// <summary>Gets the shield.</summary>
    public float Sd { get; init; }

    /// <summary>Gets the maximum health.</summary>
    public float MaxHp { get; init; }

    /// <summary>Gets the maximum shield.</summary>
    public float MaxSd { get; init; }

    /// <summary>Gets the defense against players.</summary>
    public float Defense { get; init; }

    /// <summary>Gets the attack speed.</summary>
    public float Speed { get; init; }

    /// <summary>Gets a value indicating whether the character has learned the combo.</summary>
    public bool CanCombo { get; init; }

    /// <summary>Gets or sets the active effects with their source, which only the <see cref="PvpWatcher"/> knows.</summary>
    public BuffInfo[] Buffs { get; set; } = [];

    /// <summary>Gets the worn items.</summary>
    public GearItem[] Gear { get; init; } = [];

    /// <summary>Takes the current state of a player.</summary>
    /// <param name="player">Player to describe.</param>
    /// <param name="hp">Health to report instead of the current one.</param>
    /// <param name="sd">Shield to report instead of the current one.</param>
    /// <returns>The state of the player.</returns>
    public static WatcherProfile Take(Player player, float? hp, float? sd)
    {
        var attr = player.Attributes!;
        var character = player.SelectedCharacter!;
        return new WatcherProfile
        {
            Character = character.Id,
            Id = Convert.ToHexString(SHA256.HashData(character.Id.ToByteArray()))[..24],
            Line = character.CharacterClass!.Number & ~3,
            Bot = player.Account?.IsBot == true || player.IsTemplatePlayer,
            Level = attr[Stats.Level],
            Reset = attr[Stats.Resets],
            Build = [attr[Stats.TotalStrength], attr[Stats.TotalAgility], attr[Stats.TotalVitality], attr[Stats.TotalEnergy], attr[Stats.TotalLeadership]],
            Hp = hp ?? attr[Stats.CurrentHealth],
            Sd = sd ?? attr[Stats.CurrentShield],
            MaxHp = attr[Stats.MaximumHealth],
            MaxSd = attr[Stats.MaximumShield],
            Defense = attr[Stats.DefensePvp],
            Speed = attr[Stats.AttackSpeedAny],
            CanCombo = attr[Stats.IsSkillComboAvailable] > 0,
            EffectIds = player.MagicEffectList.GetActiveEffectsSnapshot().Select(e => e.Id).ToArray(),
            Gear = player.Inventory?.Items.Where(i => i.ItemSlot <= InventoryConstants.LastEquippableItemSlotIndex).Select(i => new GearItem(
                i.ItemSlot,
                i.Definition?.Group,
                i.Definition?.Number,
                i.Level,
                i.ItemOptions.Where(o => o.ItemOption?.OptionType == ItemOptionTypes.Excellent).Select(o => o.ItemOption!.Number).ToArray(),
                i.ItemSetGroups.Any(g => g.AncientSetDiscriminator != 0))).ToArray() ?? [],
        };
    }

    /// <summary>A worn item.</summary>
    /// <param name="Slot">Slot of the inventory.</param>
    /// <param name="Group">Group of the item.</param>
    /// <param name="Number">Number of the item in its group.</param>
    /// <param name="Level">Level of the item.</param>
    /// <param name="Excellent">Numbers of the excellent options.</param>
    /// <param name="Ancient">Whether it's part of an ancient set.</param>
    internal sealed record GearItem(byte Slot, byte? Group, short? Number, byte Level, int[] Excellent, bool Ancient);

    /// <summary>An active magic effect.</summary>
    /// <param name="Id">Number of the effect.</param>
    /// <param name="External">Whether another player gave it.</param>
    internal sealed record BuffInfo(short Id, bool External);
}
