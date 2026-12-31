// <copyright file="CharacterReturnedToFarmEvent.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// A character went back to a hunting ground, because its player asked for it outside of the game or by itself after a death.
/// It's also published when it didn't work.
/// </summary>
/// <param name="ServerId">The identifier of the game server.</param>
/// <param name="TimestampUtc">The timestamp in UTC.</param>
/// <param name="CharacterName">The name of the character.</param>
/// <param name="PlaceName">The name of the place.</param>
/// <param name="Result">What became of it; <see cref="FarmReturnResult.Returned"/>, if the character hunts there now.</param>
/// <param name="Value">The value of the result, see <see cref="FarmReturnAnswer.Value"/>.</param>
/// <param name="IsAutomatic">If set to <c>true</c>, it went back by itself.</param>
public sealed record CharacterReturnedToFarmEvent(byte ServerId, DateTime TimestampUtc, string CharacterName, string PlaceName, FarmReturnResult Result, int Value, bool IsAutomatic)
    : GameEvent(ServerId, TimestampUtc);
