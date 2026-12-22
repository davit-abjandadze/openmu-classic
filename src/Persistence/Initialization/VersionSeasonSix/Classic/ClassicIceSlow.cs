// <copyright file="ClassicIceSlow.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Attributes;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.Skills;

/// <summary>
/// Lowers the chance and shortens the duration of the slow of the wizard's ice spells, Ice and Ice Storm,
/// on players on the classic server.
/// </summary>
/// <remarks>
/// In the original data, every hit on a player without an ice ring or pendant slows for 10 seconds, so a Soul Master
/// who keeps casting Ice Storm keeps a melee opponent slowed all the time and teleports away before being reached:
/// in simulated duels the Dark Knight won only 2 to 4 % against the Soul Master at 15 and 30 resets. The PvP values are checked
/// after the ice resistance, like the ones of <see cref="ClassicIceArrow"/>. Monsters slow players as before,
/// because only <see cref="MagicEffectDefinition.ChancePvp"/> and <see cref="MagicEffectDefinition.DurationPvp"/> are set.
/// </remarks>
public static class ClassicIceSlow
{
    /// <summary>
    /// The chance to slow a player with a hit, before the ice resistance of the player is considered.
    /// </summary>
    internal const float SlowChancePvp = 0.3f;

    /// <summary>
    /// The duration of the slow on a player, in seconds.
    /// </summary>
    internal const float SlowSecondsPvp = 3f;

    /// <summary>
    /// Sets the PvP chance and duration of the slow effects of Ice and Ice Storm. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The persistence context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(IContext context, GameConfiguration gameConfiguration)
    {
        var effects = gameConfiguration.Skills
            .Where(s => s.Number is (short)SkillNumber.Ice or (short)SkillNumber.IceStorm)
            .Select(s => s.MagicEffectDef)
            .OfType<MagicEffectDefinition>()
            .Distinct();
        foreach (var effect in effects)
        {
            effect.ChancePvp ??= context.CreateNew<PowerUpDefinitionValue>();
            effect.ChancePvp.ConstantValue.Value = SlowChancePvp;
            effect.DurationPvp ??= context.CreateNew<PowerUpDefinitionValue>();
            effect.DurationPvp.ConstantValue.Value = SlowSecondsPvp;
        }
    }
}
