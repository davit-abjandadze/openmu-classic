// <copyright file="FarmReturnAnswer.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// The answer to the wish of a player to send a character back to a hunting ground.
/// </summary>
/// <param name="Result">The result.</param>
/// <param name="Value">
/// The seconds until the character goes there after <see cref="FarmReturnResult.Accepted"/>, the required level after
/// <see cref="FarmReturnResult.LevelTooLow"/>, or the required zen after <see cref="FarmReturnResult.NotEnoughZen"/>.
/// </param>
public readonly record struct FarmReturnAnswer(FarmReturnResult Result, int Value = 0);
