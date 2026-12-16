// <copyright file="ClassicIceArrow.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Attributes;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.Skills;

/// <summary>
/// Lowers the chance of the Ice Arrow skill to freeze players on the classic server.
/// </summary>
/// <remarks>
/// In the original data, a hit of Ice Arrow freezes with the chance of 1 / (ice resistance + 1): always without
/// an ice ring or pendant, which made the fairy elf too strong in PvP. The PvP chance of the freeze effect is checked
/// after the resistance, so both chances multiply: 50 % without resistance, 25 % with an ice ring +0, about 8 % with +4.
/// Monsters are frozen as before, because only <see cref="MagicEffectDefinition.ChancePvp"/> is set.
/// The effect is shared with Ice Arrow Strengthener, which gets the same chance.
/// </remarks>
public static class ClassicIceArrow
{
    /// <summary>
    /// The chance to freeze a player with a hit, before the ice resistance of the player is considered.
    /// </summary>
    internal const float FreezeChancePvp = 0.5f;

    /// <summary>
    /// Sets the PvP chance of the freeze effect of Ice Arrow. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The persistence context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(IContext context, GameConfiguration gameConfiguration)
    {
        if (gameConfiguration.Skills.FirstOrDefault(s => s.Number == (short)SkillNumber.IceArrow)?.MagicEffectDef is not { } effect)
        {
            return;
        }

        effect.ChancePvp ??= context.CreateNew<PowerUpDefinitionValue>();
        effect.ChancePvp.ConstantValue.Value = FreezeChancePvp;
    }
}
