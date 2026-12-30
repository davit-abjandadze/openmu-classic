// <copyright file="LoginAttemptWarnings.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions;

using System.Threading;

/// <summary>
/// Limits how often a player is warned that somebody tries to log in with the account.
/// </summary>
/// <remarks>
/// A client which lost its connection logs in again by itself every few seconds until it works. That's one event for
/// the player, not a dozen of messages.
/// </remarks>
internal sealed class LoginAttemptWarnings
{
    /// <summary>
    /// The minimum time between two warnings of the same account.
    /// </summary>
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromMinutes(1);

    private readonly Dictionary<string, DateTime> _lastWarnings = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _lock = new();

    /// <summary>
    /// Determines whether the warning should be sent now, and remembers it.
    /// </summary>
    /// <param name="loginName">The login name of the account.</param>
    /// <param name="now">The current time.</param>
    /// <returns><c>true</c>, if the warning should be sent.</returns>
    public bool TryStart(string loginName, DateTime now)
    {
        lock (this._lock)
        {
            if (this._lastWarnings.TryGetValue(loginName, out var last) && now - last < MinimumInterval)
            {
                return false;
            }

            foreach (var (name, time) in this._lastWarnings)
            {
                if (now - time >= MinimumInterval)
                {
                    this._lastWarnings.Remove(name);
                }
            }

            this._lastWarnings[loginName] = now;
            return true;
        }
    }
}
