// <copyright file="PvpEquipmentProfile.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using static MUnique.OpenMU.DataModel.InventoryConstants;

/// <summary>
/// Identifies a complete excellent armor set and weapon eligible for equipment-specific PvP adjustments.
/// </summary>
public class PvpEquipmentProfile
{
    /// <summary>
    /// Gets or sets the first class number of the class line.
    /// </summary>
    public byte CharacterClass { get; set; }

    /// <summary>
    /// Gets or sets the required upgrade level of every piece and the weapon.
    /// </summary>
    public byte ItemLevel { get; set; }

    /// <summary>
    /// Gets or sets the group of the profile. Two players only get equipment factors when both
    /// wear a profile of the same group at the same item level, and each group has its own factors.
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
    public byte WeaponGroup { get; set; }

    /// <summary>
    /// Gets or sets the item number of the weapon.
    /// </summary>
    public short WeaponNumber { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the same weapon must be equipped in both hands.
    /// </summary>
    public bool RequiresDualWield { get; set; }

    /// <summary>
    /// Checks the currently equipped items. A partial or mixed set keeps the regular PvP factors.
    /// </summary>
    /// <param name="inventory">The player's inventory.</param>
    /// <returns>Whether the player is wearing the configured equipment.</returns>
    internal bool Matches(IInventoryStorage inventory)
    {
        bool HasPiece(byte slot) => inventory.GetItem(slot) is { Definition: { } definition } item
            && item.Level == this.ItemLevel && definition.Number == this.ArmorNumber && item.IsExcellent();

        bool HasWeapon(byte slot) => inventory.GetItem(slot) is { Definition: { } definition } item
            && item.Level == this.ItemLevel && definition.Group == this.WeaponGroup
            && definition.Number == this.WeaponNumber && item.IsExcellent();

        return HasPiece(ArmorSlot)
            && (this.RequiresDualWield ? HasWeapon(LeftHandSlot) && HasWeapon(RightHandSlot) : HasWeapon(LeftHandSlot) || HasWeapon(RightHandSlot))
            && HasPiece(PantsSlot) && HasPiece(GlovesSlot) && HasPiece(BootsSlot)
            && (!this.RequiresHelmet || HasPiece(HelmSlot));
    }
}
