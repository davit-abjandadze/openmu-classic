// <copyright file="FarmReturnResult.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Interfaces;

/// <summary>
/// What became of the wish of a player to send a character back to a hunting ground from outside of the game.
/// </summary>
public enum FarmReturnResult
{
    /// <summary>
    /// The character goes there. What became of it is published as <see cref="CharacterReturnedToFarmEvent"/>.
    /// </summary>
    Accepted,

    /// <summary>
    /// The character is there and hunts.
    /// </summary>
    Returned,

    /// <summary>
    /// The account didn't unlock it, and its free returns are used up.
    /// </summary>
    NotUnlocked,

    /// <summary>
    /// The place isn't saved, e.g. because the player deleted it.
    /// </summary>
    UnknownPlace,

    /// <summary>
    /// The character hunts already.
    /// </summary>
    AlreadyHunting,

    /// <summary>
    /// The character can't leave its place now, e.g. because it's in an event or a window is open.
    /// </summary>
    Busy,

    /// <summary>
    /// The account is used otherwise, e.g. another character plays, or it's banned.
    /// </summary>
    AccountInUse,

    /// <summary>
    /// The settings of the MU Helper of the character were never saved.
    /// </summary>
    NoHelperSettings,

    /// <summary>
    /// The time for hunting without the game client is used up.
    /// </summary>
    SessionTimeOver,

    /// <summary>
    /// The level of the character is too low for the place. The value is the required level.
    /// </summary>
    LevelTooLow,

    /// <summary>
    /// The character has not enough zen. The value is the required amount.
    /// </summary>
    NotEnoughZen,

    /// <summary>
    /// The character is a murderer, who can't use the warp list, either.
    /// </summary>
    Murderer,

    /// <summary>
    /// The character doesn't fulfill another requirement of the map, e.g. it has no wings.
    /// </summary>
    MapRequirement,

    /// <summary>
    /// The place is too close to a boss.
    /// </summary>
    NearBoss,

    /// <summary>
    /// The place can't be reached (anymore).
    /// </summary>
    PlaceNotAvailable,

    /// <summary>
    /// It didn't work for another reason, e.g. because the game client didn't answer.
    /// </summary>
    Failed,

    /// <summary>
    /// The character is still on its way to a place.
    /// </summary>
    OnTheWay,

    /// <summary>
    /// The character left, but it stopped on the way, e.g. because its player moved it.
    /// </summary>
    StoppedOnTheWay,
}
