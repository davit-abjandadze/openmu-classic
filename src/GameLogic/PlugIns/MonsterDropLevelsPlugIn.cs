// <copyright file="MonsterDropLevelsPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Lets monsters drop items like a monster of another level. For example, the strong monsters of Aida 2
/// drop the same items as the weaker ones of Aida 1.
/// </summary>
/// <remarks>
/// It applies to everything which the <see cref="DefaultDropGenerator"/> selects by the level of the monster:
/// the random items and their item level, and the drop item groups with a minimum or maximum monster level.
/// The strength of the monster, its experience and the money, which depends on the experience, stay as they are.
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.MonsterDropLevelsPlugIn_Name), Description = nameof(PlugInResources.MonsterDropLevelsPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("7F0C5B7E-52A4-4E0B-9C43-A6D21E8B3F95")]
public class MonsterDropLevelsPlugIn : IFeaturePlugIn, ISupportCustomConfiguration<MonsterDropLevelsConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <inheritdoc />
    public MonsterDropLevelsConfiguration? Configuration { get; set; }

    /// <summary>
    /// Gets the level by which the monster drops items: the configured one, if the plugin is active and the monster is listed,
    /// and otherwise the level of the monster. Destructibles, e.g. the crystal statue of the Blood Castle, may have no level; then it's 0.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="monster">The monster.</param>
    /// <returns>The level by which the monster drops items.</returns>
    public static int GetDropLevel(IGameContext gameContext, MonsterDefinition monster)
        => gameContext.FeaturePlugIns.GetPlugIn<MonsterDropLevelsPlugIn>()?.Configuration?.Monsters.FirstOrDefault(m => m.MonsterNumber == monster.Number)?.DropLevel
           ?? (int)(monster.Attributes.FirstOrDefault(a => a.AttributeDefinition == Stats.Level)?.Value ?? 0);

    /// <inheritdoc />
    public object CreateDefaultConfig() => new MonsterDropLevelsConfiguration();
}
