// <copyright file="ClassicJewelOfChaosDrop.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;

/// <summary>
/// Lets monsters of all levels from its drop level on drop the Jewel of Chaos on the classic server.
/// </summary>
/// <remarks>
/// The original data stops it above monster level 66, so it didn't drop from the stronger monsters of Atlans and
/// not at all in Tarkan, Icarus, Aida and Kanturu, while the other jewels of the same drop group have no upper limit.
/// The chance of the group (see <see cref="ClassicRates"/>) stays and is shared by all of its possible items. So with one
/// more item, each of the others drops a bit less often from the monsters above level 66 than before.
/// </remarks>
public static class ClassicJewelOfChaosDrop
{
    /// <summary>
    /// Removes the maximum monster level of the drop. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(GameConfiguration gameConfiguration)
    {
        var jewelOfChaos = ItemConstants.JewelOfChaos;
        if (gameConfiguration.Items.FirstOrDefault(i => i.Group == jewelOfChaos.Group && i.Number == jewelOfChaos.Number) is { } item)
        {
            item.MaximumDropLevel = null;
        }
    }
}
