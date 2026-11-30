// <copyright file="CastleSiegePlugInConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.CastleSiege;

/// <summary>
/// The configuration of the <see cref="CastleSiegePlugIn"/>.
/// </summary>
public class CastleSiegePlugInConfiguration
{
    /// <summary>
    /// Gets or sets the identifiers of the game servers which host the Castle Siege.
    /// When it's empty, every game server hosts its own Castle Siege.
    /// </summary>
    /// <remarks>
    /// All game servers share the same castle data in the database, e.g. the owner and the registered guilds.
    /// When more than one game server hosts the siege, each of them runs its own battle and the one which ends last
    /// decides the owner. That's why a server with multiple game servers should name exactly one here.
    /// </remarks>
    [Display(Name = "Game servers", Description = "The ids of the game servers which host the Castle Siege, e.g. 0. Empty: every game server runs its own siege, which share the same castle data. Name exactly one server when you run several.")]
    public ICollection<byte> GameServerIds { get; set; } = new List<byte>();
}
