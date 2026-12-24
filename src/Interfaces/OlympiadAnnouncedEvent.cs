// <copyright file="OlympiadAnnouncedEvent.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// The registration of the Olympiad opens soon, opened, or is still open.
/// </summary>
/// <param name="ServerId">The identifier of the game server which hosts the Olympiad.</param>
/// <param name="TimestampUtc">The timestamp, in UTC, when the event happened. It's before <paramref name="OpensAtUtc"/>, if the registration opens soon.</param>
/// <param name="OpensAtUtc">The time, in UTC, when the registration opens or opened.</param>
/// <param name="ClosesAtUtc">The time, in UTC, when the registration closes.</param>
/// <param name="IsReminder">If set to <c>true</c>, the opening was already announced and the registration is still open.</param>
public sealed record OlympiadAnnouncedEvent(byte ServerId, DateTime TimestampUtc, DateTime OpensAtUtc, DateTime ClosesAtUtc, bool IsReminder)
    : GameEvent(ServerId, TimestampUtc);
