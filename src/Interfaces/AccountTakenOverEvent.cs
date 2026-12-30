// <copyright file="AccountTakenOverEvent.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// Somebody logged into an account with the correct password, which ended the session of the account on another device.
/// </summary>
/// <param name="ServerId">The identifier of the game server of the new login.</param>
/// <param name="TimestampUtc">The timestamp, in UTC.</param>
/// <param name="LoginName">The login name of the account.</param>
public sealed record AccountTakenOverEvent(byte ServerId, DateTime TimestampUtc, string LoginName)
    : GameEvent(ServerId, TimestampUtc);
