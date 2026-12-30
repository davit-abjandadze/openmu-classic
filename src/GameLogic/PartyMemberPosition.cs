// <copyright file="PartyMemberPosition.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

using MUnique.OpenMU.Pathfinding;

/// <summary>
/// The place where a member of a party is.
/// </summary>
/// <param name="Member">The member.</param>
/// <param name="MapNumber">The number of the map.</param>
/// <param name="Position">The position on the map.</param>
public readonly record struct PartyMemberPosition(IPartyMember Member, ushort MapNumber, Point Position);
