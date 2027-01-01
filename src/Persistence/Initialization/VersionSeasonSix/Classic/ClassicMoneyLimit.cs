// <copyright file="ClassicMoneyLimit.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;

/// <summary>
/// The money which a character can carry on the classic server. The packets of the original client can't hold more than
/// <see cref="int.MaxValue"/>, but the open source client can show more. The vault keeps its limit.
/// </summary>
public static class ClassicMoneyLimit
{
    /// <summary>
    /// The maximum money in the inventory of a character. The Season 6 data limits it to 2,147,483,647.
    /// </summary>
    internal const long MaximumInventoryMoney = 10_000_000_000;

    /// <summary>
    /// Raises the maximum money of the inventory. A limit which was already changed is kept.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(GameConfiguration gameConfiguration)
    {
        if (gameConfiguration.MaximumInventoryMoney == int.MaxValue)
        {
            gameConfiguration.MaximumInventoryMoney = MaximumInventoryMoney;
        }
    }
}
