// <copyright file="UpcomingAnnouncements.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks;

using MUnique.OpenMU.Interfaces;

/// <summary>
/// Announces the next start of a periodic task at the configured times before it, and tracks which of these announcements have been sent.
/// </summary>
internal sealed class UpcomingAnnouncements
{
    /// <summary>
    /// The time after an announcement point in which it's still announced, e.g. after a short hiccup of the periodic tick.
    /// </summary>
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(30);

    private readonly HashSet<(DateTime StartUtc, TimeSpan LeadTime)> _announced = new();

    /// <summary>
    /// Sends the message to all players, if one of the lead times before the next start has been reached and wasn't announced yet.
    /// </summary>
    /// <param name="gameContext">The game context.</param>
    /// <param name="nextStartUtc">The next start, in UTC.</param>
    /// <param name="leadTimes">The times before the start, at which it's announced.</param>
    /// <param name="message">The message. The placeholder {0} is the number of minutes until the start.</param>
    /// <param name="utcNow">The current point in time, in UTC.</param>
    public async ValueTask AnnounceAsync(IGameContext gameContext, DateTime nextStartUtc, IEnumerable<TimeSpan> leadTimes, LocalizedString message, DateTime utcNow)
    {
        foreach (var leadTime in leadTimes.Where(t => t > TimeSpan.Zero))
        {
            var announceAtUtc = nextStartUtc - leadTime;
            if (utcNow < announceAtUtc || utcNow >= announceAtUtc + Tolerance
                || !this.TryMarkAnnounced(nextStartUtc, leadTime))
            {
                continue;
            }

            var minutes = (int)Math.Max(1, Math.Round((nextStartUtc - utcNow).TotalMinutes));
            await gameContext.SendGlobalNotificationAsync(message, minutes).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Marks the announcement as sent, unless it was sent before.
    /// </summary>
    /// <param name="startUtc">The start which is announced.</param>
    /// <param name="leadTime">The lead time of the announcement.</param>
    /// <returns><c>true</c>, if it wasn't sent before; otherwise, <c>false</c>.</returns>
    private bool TryMarkAnnounced(DateTime startUtc, TimeSpan leadTime)
    {
        lock (this._announced)
        {
            // Announcements of past starts are not needed anymore.
            this._announced.RemoveWhere(a => a.StartUtc < startUtc);
            return this._announced.Add((startUtc, leadTime));
        }
    }
}
