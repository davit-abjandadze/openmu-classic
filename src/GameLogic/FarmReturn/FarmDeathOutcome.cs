// <copyright file="FarmDeathOutcome.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.FarmReturn;

/// <summary>
/// What the death of a character means for the way back to its hunting ground.
/// </summary>
/// <param name="ReturnsInSeconds">The seconds after which it goes back by itself; <c>null</c>, if it doesn't.</param>
/// <param name="WasSentBack">If set to <c>true</c>, it was sent back to a hunting ground since the last death.</param>
internal readonly record struct FarmDeathOutcome(int? ReturnsInSeconds, bool WasSentBack);
