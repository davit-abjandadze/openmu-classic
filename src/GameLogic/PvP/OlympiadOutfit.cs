// <copyright file="OlympiadOutfit.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

/// <summary>A copy of the publicly visible appearance, independent of the owning account and its context.</summary>
internal sealed class OlympiadOutfit : AppearanceData
{
    /// <summary>Initializes a new instance of the <see cref="OlympiadOutfit"/> class.</summary>
    /// <param name="character">The title holder.</param>
    /// <param name="live">The online appearance, if available.</param>
    internal OlympiadOutfit(Character character, IAppearanceData? live = null)
    {
        this.CharacterId = character.Id;
        this.Name = character.Name;
        this.CharacterClass = character.CharacterClass;
        this.FullAncientSetEquipped = live?.FullAncientSetEquipped ?? character.HasFullAncientSetEquipped();
        var items = live?.EquippedItems ?? character.Inventory?.Items
            .Where(i => i.ItemSlot <= InventoryConstants.LastEquippableItemSlotIndex && i.Definition is not null)
            .Select(i => i.GetAppearance()) ?? [];
        this.EquippedItems = items.OrderBy(i => i.ItemSlot).ToArray();
    }

    /// <summary>Gets the character identity used for title checks.</summary>
    internal Guid CharacterId { get; }

    /// <summary>Gets the overhead name.</summary>
    internal string Name { get; }

    /// <summary>Checks whether an existing display can remain in view.</summary>
    /// <param name="other">The newly captured appearance.</param>
    internal bool Matches(OlympiadOutfit other)
        => this.CharacterId == other.CharacterId && this.Name == other.Name
           && this.CharacterClass?.Number == other.CharacterClass?.Number
           && this.FullAncientSetEquipped == other.FullAncientSetEquipped
           && this.EquippedItems.Count == other.EquippedItems.Count
           && this.EquippedItems.Zip(other.EquippedItems).All(pair =>
               pair.First.ItemSlot == pair.Second.ItemSlot && pair.First.Level == pair.Second.Level
               && pair.First.Definition?.Group == pair.Second.Definition?.Group
               && pair.First.Definition?.Number == pair.Second.Definition?.Number
               && pair.First.VisibleOptions.Select(o => o.Id).SequenceEqual(pair.Second.VisibleOptions.Select(o => o.Id)));
}
