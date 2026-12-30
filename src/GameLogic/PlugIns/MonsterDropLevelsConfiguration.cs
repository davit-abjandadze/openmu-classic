// <copyright file="MonsterDropLevelsConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using MUnique.OpenMU.DataModel.Composition;

/// <summary>
/// The configuration of the <see cref="MonsterDropLevelsPlugIn"/>.
/// </summary>
public class MonsterDropLevelsConfiguration
{
    /// <summary>
    /// Gets or sets the drop levels per monster. Monsters which aren't listed drop items by their own level.
    /// </summary>
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MonsterDropLevelsConfiguration_Monsters_Name), Description = nameof(PlugInResources.MonsterDropLevelsConfiguration_Monsters_Description))]
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<MonsterDropLevel> Monsters { get; set; } = [];

    /// <summary>
    /// The drop level of a monster.
    /// </summary>
    public class MonsterDropLevel
    {
        /// <summary>
        /// Gets or sets the number of the monster.
        /// </summary>
        [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MonsterDropLevelsConfiguration_MonsterNumber_Name))]
        public short MonsterNumber { get; set; }

        /// <summary>
        /// Gets or sets the level by which the monster drops items.
        /// </summary>
        [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.MonsterDropLevelsConfiguration_DropLevel_Name), Description = nameof(PlugInResources.MonsterDropLevelsConfiguration_DropLevel_Description))]
        public int DropLevel { get; set; }
    }
}
