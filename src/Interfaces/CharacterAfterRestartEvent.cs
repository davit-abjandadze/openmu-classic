// <copyright file="CharacterAfterRestartEvent.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// The server was restarted while a character was in the game, and now it's clear what became of the character.
/// </summary>
/// <param name="ServerId">The identifier of the game server.</param>
/// <param name="TimestampUtc">The timestamp in UTC.</param>
/// <param name="CharacterName">The name of the character.</param>
/// <param name="Outcome">What became of the character.</param>
public sealed record CharacterAfterRestartEvent(byte ServerId, DateTime TimestampUtc, string CharacterName, RestartOutcome Outcome)
    : GameEvent(ServerId, TimestampUtc);
