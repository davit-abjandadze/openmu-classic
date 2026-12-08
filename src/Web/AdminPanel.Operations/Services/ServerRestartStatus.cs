// <copyright file="ServerRestartStatus.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Services;

/// <summary>
/// A snapshot of the restart which the admin panel announced.
/// </summary>
/// <param name="State">The state.</param>
/// <param name="RestartAt">The time of the restart, while one is scheduled.</param>
/// <param name="RequestedBy">The name of the admin who scheduled the current or last restart.</param>
/// <param name="Failure">The reason why the last restart didn't happen.</param>
/// <param name="FailureDetail">The message of the host or the file system about the failure.</param>
public sealed record ServerRestartStatus(
    ServerRestartState State,
    DateTimeOffset? RestartAt,
    string? RequestedBy,
    ServerRestartFailure Failure,
    string? FailureDetail)
{
    /// <summary>
    /// Gets the status when no restart was scheduled since the start.
    /// </summary>
    public static ServerRestartStatus Idle { get; } = new(ServerRestartState.Idle, null, null, ServerRestartFailure.None, null);
}
