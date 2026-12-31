// <copyright file="CharacterDiedEvent.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// A character of a player died, outside of events and duels.
/// </summary>
/// <param name="ServerId">The identifier of the game server.</param>
/// <param name="TimestampUtc">The timestamp in UTC.</param>
/// <param name="CharacterName">The name of the character.</param>
/// <param name="KillerName">The name of the monster or player which killed it, if there is one.</param>
/// <param name="MapName">The name of the map on which it died.</param>
/// <param name="IsOffline">If set to <c>true</c>, the character was hunting without its player, and that ended with the death.</param>
/// <param name="ReturnsInSeconds">The seconds after which the character goes back to its hunting ground by itself; <c>null</c>, if it doesn't.</param>
public sealed record CharacterDiedEvent(byte ServerId, DateTime TimestampUtc, string CharacterName, string? KillerName, string MapName, bool IsOffline, int? ReturnsInSeconds = null)
    : GameEvent(ServerId, TimestampUtc);
