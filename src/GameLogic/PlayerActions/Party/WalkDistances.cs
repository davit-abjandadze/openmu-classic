// <copyright file="WalkDistances.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Party;

using MUnique.OpenMU.Pathfinding;

/// <summary>
/// The number of steps from one place of a map to all others which can be reached on foot.
/// </summary>
internal sealed class WalkDistances
{
    private const int Unreachable = -1;

    private readonly int[,] _distances;

    /// <summary>
    /// Initializes a new instance of the <see cref="WalkDistances"/> class.
    /// </summary>
    /// <param name="walkMap">The grid of walkable coordinates.</param>
    /// <param name="start">The place from which the distances are measured.</param>
    public WalkDistances(bool[,] walkMap, Point start)
    {
        this._distances = new int[walkMap.GetLength(0), walkMap.GetLength(1)];
        this.Measure(walkMap, start);
    }

    /// <summary>
    /// Gets the distance to the nearest coordinate of the area.
    /// </summary>
    /// <param name="area">The area.</param>
    /// <returns>The distance, or <see langword="null"/>, if no coordinate of the area can be reached.</returns>
    public int? GetDistance(Gate area)
    {
        int? result = null;
        for (int x = area.X1; x <= area.X2; x++)
        {
            for (int y = area.Y1; y <= area.Y2; y++)
            {
                var distance = this._distances[x, y];
                if (distance != Unreachable && (result is null || distance < result))
                {
                    result = distance;
                }
            }
        }

        return result;
    }

    private void Measure(bool[,] walkMap, Point start)
    {
        var distances = this._distances;
        for (int x = 0; x < distances.GetLength(0); x++)
        {
            for (int y = 0; y < distances.GetLength(1); y++)
            {
                distances[x, y] = Unreachable;
            }
        }

        var open = new Queue<(int X, int Y)>();
        distances[start.X, start.Y] = 0;
        open.Enqueue((start.X, start.Y));
        while (open.TryDequeue(out var current))
        {
            for (int x = Math.Max(current.X - 1, 0); x <= Math.Min(current.X + 1, distances.GetLength(0) - 1); x++)
            {
                for (int y = Math.Max(current.Y - 1, 0); y <= Math.Min(current.Y + 1, distances.GetLength(1) - 1); y++)
                {
                    if (walkMap[x, y] && distances[x, y] == Unreachable)
                    {
                        distances[x, y] = distances[current.X, current.Y] + 1;
                        open.Enqueue((x, y));
                    }
                }
            }
        }
    }
}
