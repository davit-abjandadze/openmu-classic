// <copyright file="ClassicPveBuff.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// Adds the attribute of the buff against monsters (see <see cref="PveBuffPlugIn"/>), which is granted to accounts for donations.
/// </summary>
internal static class ClassicPveBuff
{
    /// <summary>
    /// Adds the attribute, if it's missing.
    /// </summary>
    /// <param name="context">The persistence context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(IContext context, GameConfiguration gameConfiguration)
    {
        var status = PveBuffPlugIn.Status;
        if (gameConfiguration.Attributes.All(a => a.Id != status.Id))
        {
            gameConfiguration.Attributes.Add(context.CreateNew<AttributeDefinition>(status.Id, status.Designation, status.Description));
        }
    }
}
