// <copyright file="FarmPlaceCheck.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.FarmReturn;

using MUnique.OpenMU.Interfaces;

/// <summary>
/// The result of <see cref="FarmPlaceRules.CheckAsync"/>.
/// </summary>
/// <param name="Answer">The answer; <see cref="FarmReturnResult.Accepted"/>, if the character may go to the place.</param>
/// <param name="Gate">The gate of one tile, which leads to the place.</param>
/// <param name="WarpGate">The gate of the warp list from which the place is reached on foot.</param>
/// <param name="WarpCosts">The zen for the way.</param>
/// <param name="StartCosts">The zen for the start of the hunting.</param>
internal readonly record struct FarmPlaceCheck(FarmReturnAnswer Answer, ExitGate? Gate = null, ExitGate? WarpGate = null, int WarpCosts = 0, int StartCosts = 0)
{
    /// <summary>
    /// Gets a value indicating whether the character may go to the place.
    /// </summary>
    public bool IsAccepted => this.Answer.Result == FarmReturnResult.Accepted;
}
