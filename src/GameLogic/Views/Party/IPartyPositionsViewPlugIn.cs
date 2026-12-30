// <copyright file="IPartyPositionsViewPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Views.Party;

/// <summary>
/// The view about where the members of the party are.
/// </summary>
public interface IPartyPositionsViewPlugIn : IViewPlugIn
{
    /// <summary>
    /// Updates the positions of the party members.
    /// </summary>
    /// <param name="positions">All known positions, including the one of the player itself. They replace the previous ones.</param>
    ValueTask UpdatePartyPositionsAsync(IReadOnlyList<PartyMemberPosition> positions);
}
