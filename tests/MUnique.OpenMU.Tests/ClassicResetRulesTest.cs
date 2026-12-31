// <copyright file="ClassicResetRulesTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic.Resets;

/// <summary>
/// Tests for the rising required level and server reset limit of the <see cref="ResetConfiguration"/>,
/// and for the <see cref="ResetExperienceRateConfiguration"/>.
/// </summary>
[TestFixture]
public class ClassicResetRulesTest
{
    private static readonly DateTime Start = new(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Tests that the required level rises by 10 per reset from 350 up to 400.
    /// </summary>
    [TestCase(0, 350)]
    [TestCase(1, 360)]
    [TestCase(2, 370)]
    [TestCase(3, 380)]
    [TestCase(4, 390)]
    [TestCase(5, 400)]
    [TestCase(30, 400)]
    public void RequiredLevelRisesUpToMaximum(int currentResets, int expectedLevel)
    {
        var configuration = new ResetConfiguration { RequiredLevel = 350, RequiredLevelIncreasePerReset = 10, MaximumRequiredLevel = 400 };
        Assert.That(configuration.GetRequiredLevel(currentResets), Is.EqualTo(expectedLevel));
    }

    /// <summary>
    /// Tests that the required level stays constant without an increase.
    /// </summary>
    [Test]
    public void RequiredLevelIsConstantByDefault()
    {
        var configuration = new ResetConfiguration { RequiredLevel = 400 };
        Assert.That(configuration.GetRequiredLevel(20), Is.EqualTo(400));
    }

    /// <summary>
    /// Tests that the server reset limit rises by one per day, up to the reset limit.
    /// </summary>
    [TestCase(-5.0, 1)]
    [TestCase(0.0, 1)]
    [TestCase(23.9, 1)]
    [TestCase(24.0, 2)]
    [TestCase(24 * 10.5, 11)]
    [TestCase(24 * 54.0, 55)]
    [TestCase(24 * 100.0, 55)]
    public void ServerResetLimitRisesDaily(double hoursAfterStart, int expectedLimit)
    {
        var configuration = CreateServerLimitConfiguration();
        Assert.That(configuration.GetEffectiveResetLimit(Start.AddHours(hoursAfterStart), TimeZoneInfo.Utc), Is.EqualTo(expectedLimit));
    }

    /// <summary>
    /// Tests the point in time of the next rise of the server reset limit, and that it doesn't rise after reaching the limit.
    /// </summary>
    [Test]
    public void NextServerResetLimitRise()
    {
        var configuration = CreateServerLimitConfiguration();
        Assert.That(configuration.GetNextServerResetLimitRise(Start.AddHours(30), TimeZoneInfo.Utc), Is.EqualTo(Start.AddDays(2)));
        Assert.That(configuration.GetNextServerResetLimitRise(Start.AddDays(60), TimeZoneInfo.Utc), Is.Null);
    }

    /// <summary>
    /// Tests that the server reset limit rises at midnight in the time zone of the server (UTC+4), not at midnight UTC.
    /// </summary>
    [Test]
    public void ServerResetLimitRisesAtLocalMidnight()
    {
        var timeZone = TimeZoneInfo.CreateCustomTimeZone("Test+4", TimeSpan.FromHours(4), "Test+4", "Test+4");
        var configuration = CreateServerLimitConfiguration();

        // Start is 2026-11-19 00:00 UTC = 04:00 local, so the first local midnight is 2026-11-19 20:00 UTC.
        Assert.That(configuration.GetEffectiveResetLimit(Start.AddHours(19.9), timeZone), Is.EqualTo(1));
        Assert.That(configuration.GetEffectiveResetLimit(Start.AddHours(20), timeZone), Is.EqualTo(2));
        Assert.That(configuration.GetEffectiveResetLimit(Start.AddHours(24), timeZone), Is.EqualTo(2), "midnight UTC doesn't matter");
        Assert.That(configuration.GetNextServerResetLimitRise(Start.AddHours(1), timeZone), Is.EqualTo(Start.AddHours(20)));
        Assert.That(configuration.GetNextServerResetLimitRise(Start.AddHours(21), timeZone), Is.EqualTo(Start.AddHours(44)));
    }

    /// <summary>
    /// Tests that only the reset limit applies without a server reset limit start.
    /// </summary>
    [Test]
    public void WithoutServerLimitOnlyResetLimitApplies()
    {
        Assert.That(new ResetConfiguration { ResetLimit = 10 }.GetEffectiveResetLimit(Start, TimeZoneInfo.Utc), Is.EqualTo(10));
        Assert.That(new ResetConfiguration().GetEffectiveResetLimit(Start, TimeZoneInfo.Utc), Is.Null);
    }

    /// <summary>
    /// Tests the default experience multipliers by reset count.
    /// </summary>
    [TestCase(0, 3f)]
    [TestCase(4, 3f)]
    [TestCase(5, 1.6f)]
    [TestCase(14, 0.9f)]
    [TestCase(15, 0.75f)]
    [TestCase(19, 0.75f)]
    [TestCase(20, 0.6f)]
    [TestCase(24, 0.6f)]
    [TestCase(25, 0.35f)]
    [TestCase(49, 0.23f)]
    [TestCase(50, 0.2f)]
    [TestCase(200, 0.2f)]
    public void DefaultExperienceRateByResets(int resets, float expected)
    {
        Assert.That(ResetExperienceRateConfiguration.CreateDefault().GetMultiplier(resets), Is.EqualTo(expected));
    }

    private static ResetConfiguration CreateServerLimitConfiguration() => new()
    {
        ResetLimit = 55,
        ServerResetLimitStart = Start,
        ServerResetLimitInitial = 1,
        ServerResetLimitIncreasePerDay = 1,
    };
}
