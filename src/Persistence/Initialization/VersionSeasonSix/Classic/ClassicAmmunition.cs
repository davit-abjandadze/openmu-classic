// <copyright file="ClassicAmmunition.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;

/// <summary>
/// Lets the bows and crossbows of the classic server shoot without arrows and bolts.
/// </summary>
/// <remarks>
/// In the original data, every hit of a bow or crossbow uses up one arrow or bolt, and without them the fairy elf
/// can't attack (see <see cref="Stats.AmmunitionConsumptionRate"/>). On the classic server, the elf doesn't need to
/// carry and refill ammunition, like the other classes which don't need any.
/// </remarks>
public static class ClassicAmmunition
{
    /// <summary>
    /// The item group of the bows and crossbows.
    /// </summary>
    private const byte BowsGroup = 4;

    /// <summary>
    /// Sets the ammunition consumption of all bows and crossbows to zero. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(GameConfiguration gameConfiguration)
    {
        foreach (var item in gameConfiguration.Items.Where(i => i.Group == BowsGroup))
        {
            foreach (var powerUp in item.BasePowerUpAttributes.Where(p => p.TargetAttribute == Stats.AmmunitionConsumptionRate))
            {
                powerUp.BaseValue = 0;
            }
        }
    }
}
