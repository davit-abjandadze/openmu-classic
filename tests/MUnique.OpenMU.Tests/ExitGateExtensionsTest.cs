// <copyright file="ExitGateExtensionsTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Tests the placement-specific landing-point contract of exit gates.
/// </summary>
[TestFixture]
public class ExitGateExtensionsTest
{
    /// <summary>
    /// The possible points must preserve the existing random-placement bounds without defining how other
    /// consumers interpret the gate rectangle.
    /// </summary>
    [Test]
    public void PossibleLandingPointsMatchRandomPlacementBounds()
    {
        var gate = CreateGate(10, 20, 12, 22);
        var expected = new[]
        {
            new Point(10, 20),
            new Point(10, 21),
            new Point(11, 20),
            new Point(11, 21),
        };

        Assert.That(gate.GetPossibleLandingPoints(), Is.EquivalentTo(expected));
    }

    /// <summary>
    /// Equal bounds describe one landing coordinate, including at the edge of the byte coordinate range.
    /// </summary>
    [Test]
    public void PossibleLandingPointsSupportSinglePointGateAtMapEdge()
    {
        var gate = CreateGate(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue);

        Assert.That(gate.GetPossibleLandingPoints(), Is.EqualTo(new[] { new Point(byte.MaxValue, byte.MaxValue) }));
        Assert.That(gate.GetRandomPoint(), Is.EqualTo(new Point(byte.MaxValue, byte.MaxValue)));
    }

    /// <summary>
    /// Invalid reversed bounds must not be silently normalized into a different landing area.
    /// </summary>
    [Test]
    public void PossibleLandingPointsRejectReversedBounds()
    {
        var gate = CreateGate(12, 22, 10, 20);

        Assert.That(() => gate.GetPossibleLandingPoints().ToList(), Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    /// <summary>
    /// Random gate placement and possible-point enumeration must use the same coordinate domain.
    /// </summary>
    [Test]
    public void RandomPointAlwaysBelongsToPossibleLandingPoints()
    {
        var gate = CreateGate(10, 20, 13, 23);
        var possiblePoints = gate.GetPossibleLandingPoints().ToHashSet();

        Assert.That(Enumerable.Range(0, 100).Select(_ => gate.GetRandomPoint()), Is.All.Matches<Point>(possiblePoints.Contains));
    }

    /// <summary>
    /// A walkable point is selected from the walkable landing points only, so a player isn't placed on a
    /// blocked tile of a gate which also has walkable ones.
    /// </summary>
    [Test]
    public void RandomWalkablePointAvoidsBlockedTiles()
    {
        var gate = CreateGate(10, 20, 13, 23);
        var terrain = CreateTerrain((10, 20), (10, 21), (10, 22), (11, 20), (11, 21), (11, 22), (12, 20), (12, 21));
        var expected = new[] { new Point(12, 22) };

        Assert.That(Enumerable.Range(0, 50).Select(_ => gate.GetRandomWalkablePoint(terrain)).Distinct(), Is.EquivalentTo(expected));
    }

    /// <summary>
    /// When no possible landing point is walkable, a walkable tile of the gate rectangle (whose upper bounds
    /// are inclusive) is used instead.
    /// </summary>
    [Test]
    public void RandomWalkablePointFallsBackToWalkableTileOfGateRectangle()
    {
        var gate = CreateGate(10, 20, 11, 21);
        var terrain = CreateTerrain((10, 20), (10, 21), (11, 20));

        Assert.That(gate.GetRandomWalkablePoint(terrain), Is.EqualTo(new Point(11, 21)));
    }

    /// <summary>
    /// Creates a terrain on which only the specified tiles are blocked.
    /// </summary>
    private static GameMapTerrain CreateTerrain(params (byte X, byte Y)[] blockedTiles)
    {
        var terrainData = new byte[3 + (256 * 256)];
        foreach (var (x, y) in blockedTiles)
        {
            terrainData[3 + (y * 256) + x] = 4;
        }

        return new GameMapTerrain(terrainData);
    }

    private static DataModel.Configuration.ExitGate CreateGate(byte x1, byte y1, byte x2, byte y2)
    {
        return new MUnique.OpenMU.Persistence.BasicModel.ExitGate
        {
            X1 = x1,
            Y1 = y1,
            X2 = x2,
            Y2 = y2,
        };
    }
}
