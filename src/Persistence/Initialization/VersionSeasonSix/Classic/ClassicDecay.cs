// <copyright file="ClassicDecay.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.Skills;

/// <summary>
/// Shrinks the area which the Decay skill of the soul master hits on the classic server.
/// </summary>
/// <remarks>
/// Decay hits everything around the aimed point within its effect range, counted in tiles in both directions.
/// The original data has an effect range of 2, which is a square of 5 x 5 tiles, much larger than the poison cloud
/// which the client shows. With 1 it's a square of 3 x 3 tiles, the same area as Ice Storm.
/// </remarks>
public static class ClassicDecay
{
    /// <summary>
    /// The effect range of Decay around the aimed point, in tiles.
    /// </summary>
    internal const int EffectRange = 1;

    /// <summary>
    /// Sets the effect range of Decay. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The persistence context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(IContext context, GameConfiguration gameConfiguration)
    {
        if (gameConfiguration.Skills.FirstOrDefault(s => s.Number == (short)SkillNumber.Decay) is not { } decay)
        {
            return;
        }

        decay.AreaSkillSettings ??= context.CreateNew<AreaSkillSettings>();
        decay.AreaSkillSettings.EffectRange = EffectRange;
    }
}
