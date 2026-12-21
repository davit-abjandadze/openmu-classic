// <copyright file="PvpWeaponReference.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

/// <summary>
/// The weapon damage of a class line which deals its full damage against players,
/// see <see cref="PvpClassBalanceConfiguration.WeaponFactorExponent"/>.
/// </summary>
public class PvpWeaponReference
{
    /// <summary>
    /// Gets or sets the number of the first class of the class line, e.g. 0 for the Dark Wizard line.
    /// </summary>
    [Display(Name = "Character class", Description = "The number of the first class of the class line, e.g. 0 for the Dark Wizard line.")]
    public byte CharacterClass { get; set; }

    /// <summary>
    /// Gets or sets the average of the minimum and maximum physical damage of the weapons
    /// (<see cref="Attributes.Stats.MinimumPhysBaseDmgByWeapon"/>, <see cref="Attributes.Stats.MaximumPhysBaseDmgByWeapon"/>)
    /// which deals the full physical damage. 0 keeps the physical damage of the class line as it is.
    /// </summary>
    [Display(Name = "Physical weapon damage", Description = "The average of the minimum and maximum physical damage of the weapons which deals the full physical damage against players. 0 keeps the physical damage as it is.")]
    public float PhysicalDamage { get; set; }

    /// <summary>
    /// Gets or sets 100 plus the staff rise (<see cref="Attributes.Stats.StaffRise"/>) which deals the full wizardry damage.
    /// 0 keeps the wizardry damage of the class line as it is.
    /// </summary>
    [Display(Name = "Wizardry weapon damage", Description = "100 plus the staff rise which deals the full wizardry damage against players. 0 keeps the wizardry damage as it is.")]
    public float WizardryDamage { get; set; }
}
