// <copyright file="FarmReturnInfo.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// Where a character is, and where its player can send it from outside of the game.
/// </summary>
/// <param name="ServerId">The identifier of the game server on which its account was last.</param>
/// <param name="CharacterName">The name of the character.</param>
/// <param name="State">What it does at the moment.</param>
/// <param name="MapName">The name of the map on which it is; <c>null</c>, if it isn't in the game.</param>
/// <param name="SeenAtUtc">The timestamp, in UTC, when it was hunting last.</param>
/// <param name="Places">The hunting grounds. The last one of the character comes first.</param>
/// <param name="IsUnlocked">If set to <c>true</c>, the account bought the return to the hunting grounds.</param>
/// <param name="FreeReturnsLeft">The number of returns which an account without it can still try out.</param>
/// <param name="IsAutomatic">If set to <c>true</c>, the character goes back by itself after a death.</param>
/// <param name="AutomaticReturnsLeft">The number of automatic returns which are left at the moment.</param>
public sealed record FarmReturnInfo(
    byte ServerId,
    string CharacterName,
    FarmCharacterState State,
    string? MapName,
    DateTime SeenAtUtc,
    IReadOnlyList<FarmReturnPlace> Places,
    bool IsUnlocked,
    int FreeReturnsLeft,
    bool IsAutomatic,
    int AutomaticReturnsLeft);
