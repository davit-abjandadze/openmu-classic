// <copyright file="FarmReturnWalk.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.FarmReturn;

using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Watches the walk of a character to its hunting ground.
/// </summary>
internal sealed class FarmReturnWalk
{
    private readonly DateTime _startedAt;
    private Point _position;
    private DateTime _movedAt;

    /// <summary>
    /// Initializes a new instance of the <see cref="FarmReturnWalk"/> class.
    /// </summary>
    /// <param name="startedAt">The timestamp, in UTC, when it began.</param>
    /// <param name="position">The position where it began.</param>
    public FarmReturnWalk(DateTime startedAt, Point position)
    {
        this._startedAt = startedAt;
        this._movedAt = startedAt;
        this._position = position;
    }

    /// <summary>
    /// Gets a value indicating whether the character moved at all.
    /// </summary>
    public bool HasMoved { get; private set; }

    /// <summary>
    /// Updates the position of the character.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <param name="now">The current time in UTC.</param>
    public void Update(Point position, DateTime now)
    {
        if (position == this._position)
        {
            return;
        }

        this._position = position;
        this._movedAt = now;
        this.HasMoved = true;
    }

    /// <summary>
    /// Gets the time since the walk began.
    /// </summary>
    /// <param name="now">The current time in UTC.</param>
    /// <returns>The time.</returns>
    public TimeSpan GetDuration(DateTime now) => now - this._startedAt;

    /// <summary>
    /// Gets the time in which the character didn't move.
    /// </summary>
    /// <param name="now">The current time in UTC.</param>
    /// <returns>The time.</returns>
    public TimeSpan GetStandstill(DateTime now) => now - this._movedAt;
}
