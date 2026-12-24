// <copyright file="VoteReminderConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;

/// <summary>
/// The configuration of the <see cref="VoteReminderPlugIn"/>.
/// </summary>
public class VoteReminderConfiguration
{
    /// <summary>
    /// Gets or sets the time between two reminders. Zero switches them off, a shorter interval than a minute counts as a minute.
    /// </summary>
    [Display(Name = "Interval", Description = "The time between two reminders. 0 switches them off.")]
    public TimeSpan Interval { get; set; } = TimeSpan.FromHours(2);

    /// <summary>
    /// Gets or sets the time of the first reminder of a day, in the time zone of the server.
    /// The default keeps away from the full and half hours, at which the events are announced.
    /// </summary>
    [Display(Name = "First reminder of the day", Description = "The time of the first reminder of a day, in the time zone of the server. The others follow in the interval until midnight.")]
    public TimeSpan FirstAt { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Gets or sets the first line. The client breaks lines which are longer than about 40 characters.
    /// </summary>
    [Display(Name = "First line", Description = "The first golden line. The client breaks lines which are longer than about 40 characters.")]
    public string FirstLine { get; set; } = "Enjoying Old MU? Please vote for us!";

    /// <summary>
    /// Gets or sets the second line. It's not shown when it's empty.
    /// </summary>
    [Display(Name = "Second line", Description = "The second golden line. It's not shown when it's empty.")]
    public string SecondLine { get; set; } = "Free and quick: oldmu.evote.ge/vote";

    /// <summary>
    /// Gets the latest reminder of the day which was due at the given time.
    /// </summary>
    /// <param name="local">The time in the time zone of the server.</param>
    /// <returns>The time at which the reminder was due; or <c>null</c>, if there was none yet or the reminders are switched off.</returns>
    internal DateTime? GetLatestDue(DateTime local)
    {
        var first = local.Date + this.FirstAt;
        if (this.Interval <= TimeSpan.Zero || local < first)
        {
            return null;
        }

        var interval = Math.Max(this.Interval.Ticks, TimeSpan.TicksPerMinute);
        return first.AddTicks((local - first).Ticks / interval * interval);
    }
}
