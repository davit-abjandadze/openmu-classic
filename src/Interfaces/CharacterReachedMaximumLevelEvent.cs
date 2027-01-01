// <copyright file="CharacterReachedMaximumLevelEvent.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// A character reached the maximum level. After a reset, it happens again.
/// </summary>
/// <remarks>
/// It's meant for the player of the character. The news for everyone are the <see cref="CharacterLevelMilestoneEvent"/>s,
/// whose levels are configurable and which can be turned off.
/// </remarks>
/// <param name="ServerId">The identifier of the game server.</param>
/// <param name="TimestampUtc">The timestamp in UTC.</param>
/// <param name="CharacterName">The name of the character.</param>
/// <param name="Level">The reached level.</param>
/// <param name="CanReset">If set to <c>true</c>, neither the level nor the limit of the resets keeps the character from the next reset.</param>
public sealed record CharacterReachedMaximumLevelEvent(byte ServerId, DateTime TimestampUtc, string CharacterName, int Level, bool CanReset)
    : GameEvent(ServerId, TimestampUtc);
