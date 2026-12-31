// <copyright file="OfflineSessionEndedEvent.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// A character which was hunting without its game client left the game, although it's alive.
/// </summary>
/// <param name="ServerId">The identifier of the game server.</param>
/// <param name="TimestampUtc">The timestamp in UTC.</param>
/// <param name="CharacterName">The name of the character.</param>
/// <param name="Reason">The reason.</param>
public sealed record OfflineSessionEndedEvent(byte ServerId, DateTime TimestampUtc, string CharacterName, OfflineSessionEndReason Reason)
    : GameEvent(ServerId, TimestampUtc);
