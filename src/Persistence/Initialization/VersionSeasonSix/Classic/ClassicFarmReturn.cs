// <copyright file="ClassicFarmReturn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.FarmReturn;

/// <summary>
/// Adds the attribute of the return to the hunting grounds (see <see cref="FarmReturnPlugIn"/>), which is granted to accounts for donations.
/// </summary>
internal static class ClassicFarmReturn
{
    /// <summary>
    /// Adds the attribute, if it's missing.
    /// </summary>
    /// <param name="context">The persistence context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(IContext context, GameConfiguration gameConfiguration)
    {
        var status = FarmReturnPlugIn.Status;
        if (gameConfiguration.Attributes.All(a => a.Id != status.Id))
        {
            gameConfiguration.Attributes.Add(context.CreateNew<AttributeDefinition>(status.Id, status.Designation, status.Description));
        }
    }

    /// <summary>
    /// Creates the configuration of the plugin. The players of the classic server can get messages in Telegram, so they're told about it.
    /// </summary>
    /// <returns>The configuration.</returns>
    public static FarmReturnConfiguration CreateConfiguration() => new() { ShowHint = true };
}
