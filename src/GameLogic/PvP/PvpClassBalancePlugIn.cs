// <copyright file="PvpClassBalancePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Multiplies the damage which players deal to other players with a factor of their class and stage
/// (level and resets). The damage against monsters stays as it is.
/// </summary>
/// <remarks>
/// The classes grow differently with their level, resets and the items they can get,
/// so one set of attribute values can't balance them at every stage of the game.
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.PvpClassBalancePlugIn_Name), Description = nameof(PlugInResources.PvpClassBalancePlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("5C0A3E71-2B6D-4F18-9A4E-7D3B1C8F6E25")]
public class PvpClassBalancePlugIn : IFeaturePlugIn, ISupportCustomConfiguration<PvpClassBalanceConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    private PvpClassBalanceConfiguration? _configuration;

    private IReadOnlyDictionary<byte, PvpClassBalancePoint[]> _pointsByClass = new Dictionary<byte, PvpClassBalancePoint[]>();

    /// <inheritdoc />
    public PvpClassBalanceConfiguration? Configuration
    {
        get
        {
            return this._configuration;
        }

        set
        {
            this._configuration = value;
            this._pointsByClass = (value?.Points ?? [])
                .GroupBy(point => point.CharacterClass)
                .ToDictionary(group => group.Key, group => group.OrderBy(point => point.Stage).ToArray());
        }
    }

    /// <summary>
    /// Gets the factor of the damage which the player deals to another player.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <param name="damageType">The type of the damage.</param>
    /// <returns>The factor; 1, if the plugin is deactivated or has no points for the class of the player.</returns>
    public static float GetDamageFactor(Player attacker, DamageType damageType)
    {
        if (attacker.GameContext.FeaturePlugIns.GetPlugIn<PvpClassBalancePlugIn>() is not { } plugIn
            || attacker.SelectedCharacter?.CharacterClass is not { } characterClass
            || attacker.Attributes is not { } attributes)
        {
            return 1;
        }

        var stage = attributes[Stats.Level] + (attributes[Stats.Resets] * (plugIn._configuration?.LevelsPerReset ?? 0));
        return plugIn.GetDamageFactor(GetClassLine(characterClass.Number), stage, damageType != DamageType.Wizardry && damageType != DamageType.Curse);
    }

    /// <summary>
    /// Gets the factor of the damage of a class line at a stage.
    /// </summary>
    /// <param name="classLine">The number of the first class of the class line.</param>
    /// <param name="stage">The stage, see <see cref="PvpClassBalancePoint.Stage"/>.</param>
    /// <param name="isPhysical">If set to <c>true</c>, the factor of the physical damage is returned; otherwise, the one of the wizardry damage.</param>
    /// <returns>The interpolated factor; 1, if there are no points for the class line.</returns>
    public float GetDamageFactor(byte classLine, float stage, bool isPhysical)
    {
        if (!this._pointsByClass.TryGetValue(classLine, out var points) || points.Length == 0)
        {
            return 1;
        }

        float Factor(PvpClassBalancePoint point) => isPhysical ? point.PhysicalDamageFactor : point.WizardryDamageFactor;

        if (stage <= points[0].Stage)
        {
            return Factor(points[0]);
        }

        for (var i = 1; i < points.Length; i++)
        {
            var upper = points[i];
            if (stage <= upper.Stage)
            {
                var lower = points[i - 1];
                var share = (stage - lower.Stage) / (upper.Stage - lower.Stage);
                return Factor(lower) + ((Factor(upper) - Factor(lower)) * share);
            }
        }

        return Factor(points[^1]);
    }

    /// <inheritdoc />
    public object CreateDefaultConfig()
    {
        return new PvpClassBalanceConfiguration();
    }

    /// <summary>
    /// Gets the class line of a class: the number of its first class. Each class line has four class numbers.
    /// </summary>
    private static byte GetClassLine(byte classNumber) => (byte)(classNumber & ~3);
}
