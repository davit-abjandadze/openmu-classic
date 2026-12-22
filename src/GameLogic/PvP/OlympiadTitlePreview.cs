// <copyright file="OlympiadTitlePreview.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

/// <summary>State of one class at the time of an administrator's preview.</summary>
/// <param name="Monday">The title week.</param>
/// <param name="Family">Final class number.</param>
/// <param name="Official">Earned title holder.</param>
/// <param name="Manual">Temporary title holder.</param>
/// <param name="Test">Whether the appointment is cosmetic.</param>
/// <param name="Expires">End of the appointment.</param>
/// <param name="Revision">Unique appointment identifier.</param>
public sealed record OlympiadTitlePreview(DateOnly Monday, byte Family, OlympiadHero? Official, OlympiadHero? Manual, bool? Test, DateTimeOffset? Expires, Guid? Revision);
