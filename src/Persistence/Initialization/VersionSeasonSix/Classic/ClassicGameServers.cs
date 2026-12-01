// <copyright file="ClassicGameServers.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;

/// <summary>
/// Configures the game servers of the classic server: the first one is open for everybody, the second one
/// is the VIP server, which only VIP accounts can join and which gives more experience.
/// </summary>
/// <remarks>
/// The number of game servers isn't part of the data, it's given to the initialization by the caller
/// (setting <c>Database:GameServers</c> of the startup). The classic server runs with two of them.
/// The game client names the servers in its own server list (<c>Data\Local\ServerList.json</c>).
/// </remarks>
public static class ClassicGameServers
{
    /// <summary>
    /// The id of the VIP server.
    /// </summary>
    public const byte VipServerId = 1;

    /// <summary>
    /// The experience rate of the VIP server. It's multiplied with the experience rate of the game configuration,
    /// so the VIP server has 150x instead of 100x.
    /// </summary>
    public const float VipExperienceRate = 1.5f;

    /// <summary>
    /// Configures the game server, if it's the VIP server. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <param name="gameServer">The game server definition.</param>
    public static void Apply(IContext context, GameConfiguration gameConfiguration, GameServerDefinition gameServer)
    {
        if (gameServer.ServerID != VipServerId)
        {
            return;
        }

        gameServer.ExperienceRate = VipExperienceRate;
        if (gameServer.JoinRequirements.FirstOrDefault(r => r.Attribute == Stats.IsVip) is not { } requirement)
        {
            requirement = context.CreateNew<AttributeRequirement>();
            requirement.Attribute = Stats.IsVip.GetPersistent(gameConfiguration);
            gameServer.JoinRequirements.Add(requirement);
        }

        requirement.MinimumValue = 1;
    }
}
