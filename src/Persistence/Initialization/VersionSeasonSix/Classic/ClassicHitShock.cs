// <copyright file="ClassicHitShock.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;

/// <summary>
/// Protects players on the classic server from hit shocks of other players which follow each other without a break.
/// </summary>
/// <remarks>
/// Every qualifying hit shocks a player with 25 %, and the client then plays the shock animation for 0.7 seconds,
/// in which the player can't move or strike back. Fast single-target spells like Lightning hit two to four times
/// per second, so shocks chained for several seconds. After a shock by a player, hits of players can't shock again
/// for <see cref="PlayerHitShockImmunitySeconds"/>, so at least 0.8 seconds of control follow each shock.
/// The damage of the hits and the shocks by monsters stay the same.
/// </remarks>
public static class ClassicHitShock
{
    /// <summary>
    /// The seconds after a hit shock by a player in which hits of players can't shock again.
    /// </summary>
    internal const float PlayerHitShockImmunitySeconds = 1.5f;

    /// <summary>
    /// Sets the hit shock immunity of the players.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration, which must contain the attribute <see cref="Stats.PlayerHitShockImmunitySeconds"/>.</param>
    public static void Apply(IContext context, GameConfiguration gameConfiguration)
    {
        var attribute = Stats.PlayerHitShockImmunitySeconds.GetPersistent(gameConfiguration);
        var existing = gameConfiguration.GlobalBaseAttributeValues.Where(value => value.Definition?.Id == attribute.Id).ToList();
        if (existing is [{ Value: PlayerHitShockImmunitySeconds, AggregateType: AggregateType.AddRaw }])
        {
            return;
        }

        foreach (var value in existing)
        {
            gameConfiguration.GlobalBaseAttributeValues.Remove(value);
        }

        gameConfiguration.GlobalBaseAttributeValues.Add(context.CreateNew<ConstValueAttribute>(PlayerHitShockImmunitySeconds, attribute, AggregateType.AddRaw));
    }
}
