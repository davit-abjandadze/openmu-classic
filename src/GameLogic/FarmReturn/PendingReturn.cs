// <copyright file="PendingReturn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.FarmReturn;

using System.Threading;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// A character which goes back to a hunting ground.
/// </summary>
internal sealed class PendingReturn
{
    private int _isProcessing;

    /// <summary>
    /// Gets the identifier of the game server which sends the character there.
    /// </summary>
    public required byte ServerId { get; init; }

    /// <summary>
    /// Gets the character.
    /// </summary>
    public required FarmCharacter Character { get; init; }

    /// <summary>
    /// Gets the place.
    /// </summary>
    public required FarmPlace Place { get; init; }

    /// <summary>
    /// Gets the timestamp, in UTC, when the character leaves.
    /// </summary>
    public required DateTime DueAt { get; init; }

    /// <summary>
    /// Gets a value indicating whether nobody asked for it.
    /// </summary>
    public bool IsAutomatic { get; init; }

    /// <summary>
    /// Gets a value indicating whether it's given up when the character left the game. The player who closes the game after
    /// a death doesn't want an offline session, which costs zen.
    /// </summary>
    public bool EndsWithGame { get; init; }

    /// <summary>
    /// Gets a value indicating whether it also goes there when it hunts already.
    /// </summary>
    public bool EvenIfHunting { get; init; }

    /// <summary>
    /// Gets or sets the timestamp, in UTC, when the character left; <c>null</c>, as long as it waits.
    /// </summary>
    public DateTime? LeftAt { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the session without the game client was started for it.
    /// </summary>
    public bool IsNewSession { get; set; }

    /// <summary>
    /// Gets or sets the timestamp, in UTC, since when the character isn't ready, e.g. because its client loads the map.
    /// </summary>
    public DateTime? UnreadySince { get; set; }

    /// <summary>
    /// Gets or sets the timestamp, in UTC, when the character was seen on the map of the place.
    /// </summary>
    public DateTime? ArrivedAt { get; set; }

    /// <summary>
    /// Gets or sets the walk to the place; <c>null</c>, as long as it didn't begin.
    /// </summary>
    public FarmReturnWalk? Walk { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the character was put to the place, because it didn't walk there.
    /// </summary>
    public bool IsPutThere { get; set; }

    /// <summary>
    /// Gets or sets where the character waits after its death. When its player moves it, there is no automatic return.
    /// </summary>
    public (short MapNumber, Point Position)? WaitingPlace { get; set; }

    /// <summary>
    /// Marks it as processed at the moment. It's checked every second, but a step may take longer.
    /// </summary>
    /// <returns><c>true</c>, if it's not processed yet.</returns>
    public bool TryBeginStep() => Interlocked.CompareExchange(ref this._isProcessing, 1, 0) == 0;

    /// <summary>
    /// Ends the step which began with <see cref="TryBeginStep"/>.
    /// </summary>
    public void EndStep() => Interlocked.Exchange(ref this._isProcessing, 0);
}
