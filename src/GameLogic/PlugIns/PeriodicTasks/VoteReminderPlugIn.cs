// <copyright file="VoteReminderPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;

using System.Runtime.InteropServices;
using System.Threading;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Asks all players in the game from time to time to vote for the server on the website.
/// </summary>
/// <remarks>
/// It isn't a <see cref="IScheduledPlugIn"/>, because it would be listed as one of the <see cref="UpcomingEvents"/> then.
/// </remarks>
[PlugIn]
[Display(Name = "Vote reminder", Description = "Asks all players in the game from time to time to vote for the server on the website.")]
[Guid("5D0B7C52-8E4F-4C1B-9A36-2F7E61C8D094")]
public class VoteReminderPlugIn : IPeriodicTaskPlugIn, ISupportCustomConfiguration<VoteReminderConfiguration>, ISupportDefaultCustomConfiguration
{
    /// <summary>The time in which a reminder is made up for, so that a server which starts later doesn't repeat an old one.</summary>
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(30);

    private long _remindedTicks;

    /// <inheritdoc />
    public VoteReminderConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    public object CreateDefaultConfig() => new VoteReminderConfiguration();

    /// <inheritdoc />
    public ValueTask ExecuteTaskAsync(GameContext gameContext) => this.RemindAsync(gameContext, DateTime.UtcNow);

    /// <inheritdoc />
    public void ForceStart()
    {
        // do nothing.
    }

    /// <summary>
    /// Shows the reminder, if one is due and wasn't shown yet.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="utcNow">The current time, in UTC.</param>
    internal async ValueTask RemindAsync(IGameContext gameContext, DateTime utcNow)
    {
        var configuration = this.Configuration ??= new VoteReminderConfiguration();
        var local = TimeZoneInfo.ConvertTimeFromUtc(utcNow, gameContext.ServerTimeZone);

        // The ticks can overlap, so the reminder is claimed by the exchange.
        if (configuration.GetLatestDue(local) is not { } dueAt
            || local - dueAt >= Tolerance
            || Interlocked.Exchange(ref this._remindedTicks, dueAt.Ticks) == dueAt.Ticks)
        {
            return;
        }

        foreach (var line in new[] { configuration.FirstLine, configuration.SecondLine })
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                await gameContext.SendGlobalMessageAsync(line, MessageType.GoldenCenter).ConfigureAwait(false);
            }
        }
    }
}
