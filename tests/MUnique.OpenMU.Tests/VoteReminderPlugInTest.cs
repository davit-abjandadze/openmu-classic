// <copyright file="VoteReminderPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.Interfaces;

/// <summary>
/// Tests for the <see cref="VoteReminderPlugIn"/>.
/// </summary>
[TestFixture]
public class VoteReminderPlugInTest
{
    private static readonly TimeZoneInfo Tbilisi = TimeZoneInfo.CreateCustomTimeZone("Test+4", TimeSpan.FromHours(4), null, null);

    /// <summary>Checks that everybody sees both lines every two hours of the server time, each time once.</summary>
    [Test]
    public async Task EveryTwoHoursOnceAsync()
    {
        var game = GameContextTestHelper.CreateGameContext();
        game.ServerTimeZone = Tbilisi;
        var player = await PlayerTestHelper.CreatePlayerAsync(game).ConfigureAwait(false);
        await game.AddPlayerAsync(player).ConfigureAwait(false);
        var now = new DateTime(2026, 12, 24, 20, 0, 0, DateTimeKind.Utc); // midnight of the server time
        var end = now.AddDays(1);
        var shown = new List<string>();
        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Setup(p => p.ShowMessageAsync(It.IsAny<string>(), MessageType.GoldenCenter))
            .Callback((string message, MessageType _) => shown.Add($"{now.AddHours(4):HH:mm:ss} {message}"));
        var plugIn = new VoteReminderPlugIn();

        for (; now < end; now = now.AddSeconds(5))
        {
            await plugIn.RemindAsync(game, now).ConfigureAwait(false);
        }

        var expected = Enumerable.Range(0, 12).SelectMany(i => new[]
        {
            $"{i * 2:00}:10:00 Enjoying Old MU? Please vote for us!",
            $"{i * 2:00}:10:00 Free and quick: oldmu.evote.ge/vote",
        });
        Assert.That(shown, Is.EqualTo(expected));

        // A server which starts between two reminders waits for the next one.
        shown.Clear();
        now = end.AddMinutes(30);
        await new VoteReminderPlugIn().RemindAsync(game, now).ConfigureAwait(false);
        Assert.That(shown, Is.Empty);
    }

    /// <summary>Checks the switched off reminder and an interval which is too short.</summary>
    [Test]
    public void Settings()
    {
        var day = new DateTime(2026, 12, 24);
        Assert.That(new VoteReminderConfiguration { Interval = TimeSpan.Zero }.GetLatestDue(day.AddHours(5)), Is.Null);
        Assert.That(new VoteReminderConfiguration().GetLatestDue(day.AddMinutes(9)), Is.Null);
        Assert.That(new VoteReminderConfiguration { Interval = TimeSpan.FromSeconds(1) }.GetLatestDue(day.AddHours(1).AddSeconds(59)), Is.EqualTo(day.AddHours(1)));
    }
}
