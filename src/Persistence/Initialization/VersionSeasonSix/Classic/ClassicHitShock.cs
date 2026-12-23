// <copyright file="ClassicHitShock.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;

/// <summary>
/// Protects players on the classic server from hit shocks and pushes of other players which follow each other without a break.
/// </summary>
/// <remarks>
/// Every qualifying hit shocks a player with 25 %, and the client then plays the shock animation for 0.7 seconds,
/// in which the player can't move or strike back. Every Lightning hit also pushes the target to a neighbouring tile,
/// which stops its walk and cancels its action in the client. Fast single-target spells like Lightning hit two to four
/// times per second, so players could hardly move or strike back. After a shock by a player, hits of players can't
/// shock again for <see cref="PlayerHitShockImmunitySeconds"/>, and after a push by a player, they can't push again for
/// <see cref="PlayerKnockbackImmunitySeconds"/>. The damage of the hits and the effects of monsters stay the same.
/// The shock protection is longer than the push protection, because a shock costs a player who has to come close and
/// finish a combo much more than an Elf, whose bow shots a shock doesn't interrupt in the client.
/// </remarks>
public static class ClassicHitShock
{
    /// <summary>
    /// The seconds after a hit shock by a player in which hits of players can't shock again.
    /// </summary>
    internal const float PlayerHitShockImmunitySeconds = 5f;

    /// <summary>
    /// The seconds after a push by a player in which hits of players can't push again.
    /// </summary>
    internal const float PlayerKnockbackImmunitySeconds = 1.5f;

    /// <summary>
    /// Sets the hit shock and push immunity of the players.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <param name="gameConfiguration">The game configuration, which must contain the attributes <see cref="Stats.PlayerHitShockImmunitySeconds"/> and <see cref="Stats.PlayerKnockbackImmunitySeconds"/>.</param>
    public static void Apply(IContext context, GameConfiguration gameConfiguration)
    {
        SetGlobalValue(context, gameConfiguration, Stats.PlayerHitShockImmunitySeconds, PlayerHitShockImmunitySeconds);
        SetGlobalValue(context, gameConfiguration, Stats.PlayerKnockbackImmunitySeconds, PlayerKnockbackImmunitySeconds);
    }

    private static void SetGlobalValue(IContext context, GameConfiguration gameConfiguration, AttributeDefinition definition, float value)
    {
        var attribute = definition.GetPersistent(gameConfiguration);
        var existing = gameConfiguration.GlobalBaseAttributeValues.Where(v => v.Definition?.Id == attribute.Id).ToList();
        if (existing.Count == 1 && existing[0].Value == value && existing[0].AggregateType == AggregateType.AddRaw)
        {
            return;
        }

        foreach (var oldValue in existing)
        {
            gameConfiguration.GlobalBaseAttributeValues.Remove(oldValue);
        }

        gameConfiguration.GlobalBaseAttributeValues.Add(context.CreateNew<ConstValueAttribute>(value, attribute, AggregateType.AddRaw));
    }
}
