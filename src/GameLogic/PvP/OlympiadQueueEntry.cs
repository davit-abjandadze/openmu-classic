// <copyright file="OlympiadQueueEntry.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

/// <summary>One waiting registration in the administrator's view of the queue.</summary>
/// <param name="Name">Character name.</param>
/// <param name="ClassNumber">Current class, unlike the title class of the standings.</param>
/// <param name="Waiting">Time since the registration.</param>
public sealed record OlympiadQueueEntry(string Name, byte ClassNumber, TimeSpan Waiting);
