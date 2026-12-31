// <copyright file="FarmPlace.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.FarmReturn;

/// <summary>
/// A place where a character hunted, or which its player saved.
/// </summary>
/// <param name="Number">The number, see <see cref="Interfaces.FarmReturnPlace.Number"/>.</param>
/// <param name="Name">The name which the player gave, or <c>null</c>.</param>
/// <param name="MapNumber">The number of the map.</param>
/// <param name="X">The x-coordinate.</param>
/// <param name="Y">The y-coordinate.</param>
internal sealed record FarmPlace(int Number, string? Name, short MapNumber, byte X, byte Y);
