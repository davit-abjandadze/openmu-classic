// <copyright file="PvpClassBalancePlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic.PvP;

/// <summary>
/// Tests the interpolation of the damage factors of the <see cref="PvpClassBalancePlugIn"/>.
/// </summary>
[TestFixture]
public class PvpClassBalancePlugInTest
{
    private PvpClassBalancePlugIn _plugIn = null!;

    /// <summary>
    /// Sets up a plugin with two points for the wizards and one for the knights, given in the wrong order.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        var configuration = new PvpClassBalanceConfiguration();
        configuration.Points.Add(new PvpClassBalancePoint { CharacterClass = 0, Stage = 400, PhysicalDamageFactor = 1, WizardryDamageFactor = 2 });
        configuration.Points.Add(new PvpClassBalancePoint { CharacterClass = 0, Stage = 100, PhysicalDamageFactor = 1, WizardryDamageFactor = 3 });
        configuration.Points.Add(new PvpClassBalancePoint { CharacterClass = 4, Stage = 100, PhysicalDamageFactor = 0.9f, WizardryDamageFactor = 1 });
        this._plugIn = new PvpClassBalancePlugIn { Configuration = configuration };
    }

    /// <summary>
    /// Tests that the factor is interpolated between two points, and that the outer points apply beyond them.
    /// </summary>
    /// <param name="stage">The stage.</param>
    /// <param name="expected">The expected wizardry factor.</param>
    [TestCase(50, 3f)]
    [TestCase(100, 3f)]
    [TestCase(250, 2.5f)]
    [TestCase(400, 2f)]
    [TestCase(5000, 2f)]
    public void WizardryFactorIsInterpolated(float stage, float expected)
    {
        Assert.That(this._plugIn.GetDamageFactor(0, stage, false), Is.EqualTo(expected).Within(0.0001f));
    }

    /// <summary>
    /// Tests that the physical factor of a point is used for physical damage.
    /// </summary>
    [Test]
    public void PhysicalFactorIsUsedForPhysicalDamage()
    {
        Assert.That(this._plugIn.GetDamageFactor(4, 300, true), Is.EqualTo(0.9f));
        Assert.That(this._plugIn.GetDamageFactor(4, 300, false), Is.EqualTo(1f));
    }

    /// <summary>
    /// Tests that a class line without points keeps its damage.
    /// </summary>
    [Test]
    public void ClassWithoutPointsKeepsDamage()
    {
        Assert.That(this._plugIn.GetDamageFactor(8, 300, true), Is.EqualTo(1f));
    }
}
