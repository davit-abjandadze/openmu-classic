// <copyright file="OlympiadHero.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PvP;

/// <summary>One class title in the administrator's weekly preview.</summary>
/// <param name="CharacterId">Stable character identity.</param>
/// <param name="Name">Character name at the last match.</param>
/// <param name="ClassNumber">Final class of the promotion chain.</param>
/// <param name="Points">Rating at declaration.</param>
/// <param name="Wins">Victories at declaration.</param>
/// <param name="Losses">Losses at declaration.</param>
public sealed record OlympiadHero(Guid CharacterId, string Name, byte ClassNumber, int Points, int Wins, int Losses);
