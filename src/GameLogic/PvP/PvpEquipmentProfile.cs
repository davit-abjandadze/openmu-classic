// <copyright file="PvpEquipmentProfile.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using static MUnique.OpenMU.DataModel.InventoryConstants;

/// <summary>
/// Identifies an excellent armor set and weapon at one item level, for the equipment-specific PvP adjustments.
/// </summary>
/// <remarks>
/// The profiles which only differ in their <see cref="ItemLevel"/> describe one set. Each equipped piece of the set
/// counts with the factors of its own level, see <see cref="PvpClassBalancePlugIn"/>.
/// </remarks>
public class PvpEquipmentProfile
{
    private static readonly byte[] ArmorSlots = [ArmorSlot, PantsSlot, GlovesSlot, BootsSlot, HelmSlot];

    /// <summary>
    /// Gets or sets the first class number of the class line.
    /// </summary>
    public byte CharacterClass { get; set; }

    /// <summary>
    /// Gets or sets the upgrade level of the pieces and the weapon which get the factors of this level.
    /// </summary>
    public byte ItemLevel { get; set; }

    /// <summary>
    /// Gets or sets the group of the profile. Each group has its own factors.
    /// </summary>
    /// <remarks>
    /// This keeps the tables of different item sources apart when they share an item level,
    /// for example the same set upgraded to a higher level and another set which has this level from the start.
    /// </remarks>
    public byte EquipmentGroup { get; set; }

    /// <summary>
    /// Gets or sets the item number shared by the pieces in their respective armor slots.
    /// </summary>
    public short ArmorNumber { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the set includes a helmet.
    /// </summary>
    public bool RequiresHelmet { get; set; } = true;

    /// <summary>
    /// Gets or sets the item group of the weapon.
    /// </summary>
    /// <remarks>
    /// Two players of the same class line only get equipment factors against each other when their weapons
    /// belong to different groups, like the sword and the staff of the two Magic Gladiator builds.
    /// </remarks>
    public byte WeaponGroup { get; set; }

    /// <summary>
    /// Gets or sets the item number of the weapon.
    /// </summary>
    public short WeaponNumber { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the same weapon must be equipped in both hands.
    /// Then each hand is one slot of the set; otherwise, the weapon in either hand fills its only weapon slot.
    /// </summary>
    public bool RequiresDualWield { get; set; }

    /// <summary>
    /// Gets the number of slots of the set: the armor pieces and one or two weapons.
    /// </summary>
    internal int SlotCount => this.ArmorSlotCount + (this.RequiresDualWield ? 2 : 1);

    private int ArmorSlotCount => this.RequiresHelmet ? ArmorSlots.Length : ArmorSlots.Length - 1;

    /// <summary>
    /// Determines whether two profiles describe the same set, at any item level.
    /// </summary>
    /// <param name="other">The other profile.</param>
    /// <returns>Whether only the item levels of the profiles may differ.</returns>
    internal bool IsSameSet(PvpEquipmentProfile other)
        => this.CharacterClass == other.CharacterClass && this.EquipmentGroup == other.EquipmentGroup
           && this.ArmorNumber == other.ArmorNumber && this.RequiresHelmet == other.RequiresHelmet
           && this.WeaponGroup == other.WeaponGroup && this.WeaponNumber == other.WeaponNumber
           && this.RequiresDualWield == other.RequiresDualWield;

    /// <summary>
    /// Gets the level of the excellent piece of this set in one of its slots, whatever its <see cref="ItemLevel"/>.
    /// </summary>
    /// <param name="inventory">The player's inventory.</param>
    /// <param name="index">The index of the slot, below <see cref="SlotCount"/>.</param>
    /// <returns>The level of the piece; <c>null</c>, if the slot holds no excellent piece of the set.</returns>
    internal byte? GetPieceLevel(IInventoryStorage inventory, int index)
    {
        var armorSlots = this.ArmorSlotCount;
        if (index < armorSlots)
        {
            var piece = inventory.GetItem(ArmorSlots[index]);
            return piece?.Definition?.Number == this.ArmorNumber && piece.IsExcellent() ? piece.Level : null;
        }

        if (this.RequiresDualWield)
        {
            return this.GetWeaponLevel(inventory, index == armorSlots ? LeftHandSlot : RightHandSlot);
        }

        return this.GetWeaponLevel(inventory, LeftHandSlot) ?? this.GetWeaponLevel(inventory, RightHandSlot);
    }

    /// <summary>
    /// Counts the equipped excellent pieces of this set, whatever their levels.
    /// </summary>
    /// <param name="inventory">The player's inventory.</param>
    /// <returns>The number of slots which hold a piece of the set.</returns>
    internal int CountPieces(IInventoryStorage inventory)
    {
        var count = 0;
        for (var i = 0; i < this.SlotCount; i++)
        {
            if (this.GetPieceLevel(inventory, i).HasValue)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Determines whether the player holds the excellent weapon of this set in either hand.
    /// </summary>
    /// <param name="inventory">The player's inventory.</param>
    /// <returns>Whether the weapon is equipped.</returns>
    internal bool HoldsWeapon(IInventoryStorage inventory)
        => this.GetWeaponLevel(inventory, LeftHandSlot).HasValue || this.GetWeaponLevel(inventory, RightHandSlot).HasValue;

    private byte? GetWeaponLevel(IInventoryStorage inventory, byte slot)
    {
        var weapon = inventory.GetItem(slot);
        if (weapon?.Definition is not { } definition
            || definition.Group != this.WeaponGroup
            || definition.Number != this.WeaponNumber
            || !weapon.IsExcellent())
        {
            return null;
        }

        return weapon.Level;
    }
}
