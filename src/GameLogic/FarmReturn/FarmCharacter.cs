// <copyright file="FarmCharacter.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.FarmReturn;

/// <summary>
/// What the server remembers about a character, so that it can go back to its hunting ground.
/// </summary>
/// <param name="CharacterId">The identifier of the character, which stays the same when it gets another name.</param>
/// <param name="LoginName">The login name of its account.</param>
/// <param name="CharacterName">The name of the character.</param>
internal sealed record FarmCharacter(Guid CharacterId, string LoginName, string CharacterName)
{
    /// <summary>
    /// Gets the places which the player saved.
    /// </summary>
    public IReadOnlyList<FarmPlace> Places { get; init; } = [];

    /// <summary>
    /// Gets the highest number which a saved place ever had. A number isn't used again, because an old message may still
    /// have a button for it.
    /// </summary>
    public int LastPlaceNumber { get; init; }

    /// <summary>
    /// Gets the place where the character hunted last.
    /// </summary>
    public FarmPlace? LastPlace { get; init; }

    /// <summary>
    /// Gets a value indicating whether the character goes back by itself after a death.
    /// </summary>
    public bool IsAutomatic { get; init; }

    /// <summary>
    /// Gets the timestamp, in UTC, when the character hunted last.
    /// </summary>
    public DateTime HuntedAtUtc { get; init; }
}
