// <copyright file="MonsterDamageByClassConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using MUnique.OpenMU.DataModel.Composition;

/// <summary>
/// The configuration of the <see cref="MonsterDamageByClassPlugIn"/>.
/// </summary>
public class MonsterDamageByClassConfiguration
{
    /// <summary>
    /// Gets or sets the damage factors per character class and reset count. Between two reset counts of a class, the factor changes evenly;
    /// below the lowest and above the highest one, their factor applies. Classes which aren't listed deal their normal damage.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MonsterDamageByClassConfiguration_Classes_Name), Description = nameof(PlugInResources.MonsterDamageByClassConfiguration_Classes_Description))]
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<ClassDamageFactor> Classes { get; set; } = [];

    /// <summary>
    /// The damage factor of a character class at a reset count.
    /// </summary>
    public class ClassDamageFactor
    {
        /// <summary>
        /// Gets or sets the number of the character class.
        /// </summary>
        [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MonsterDamageByClassConfiguration_ClassNumber_Name))]
        public byte ClassNumber { get; set; }

        /// <summary>
        /// Gets or sets the reset count.
        /// </summary>
        [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MonsterDamageByClassConfiguration_Resets_Name), Description = nameof(PlugInResources.MonsterDamageByClassConfiguration_Resets_Description))]
        public int Resets { get; set; }

        /// <summary>
        /// Gets or sets the factor of the damage which a player of the class with <see cref="Resets"/> deals to a monster.
        /// </summary>
        [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MonsterDamageByClassConfiguration_DamageFactor_Name), Description = nameof(PlugInResources.MonsterDamageByClassConfiguration_DamageFactor_Description))]
        public float DamageFactor { get; set; } = 1;

        /// <inheritdoc />
        public override string ToString() => $"Class {this.ClassNumber}, {this.Resets} resets: x{this.DamageFactor}";
    }
}
