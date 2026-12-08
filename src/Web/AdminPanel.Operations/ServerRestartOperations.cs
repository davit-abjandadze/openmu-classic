// <copyright file="ServerRestartOperations.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations;

using System.Text.Json.Nodes;
using System.Threading;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Services;

/// <summary>Announces a restart of the whole server to the players and lets the host carry it out.</summary>
/// <param name="restart">The countdown of the restart.</param>
/// <param name="executor">The authorized audit executor.</param>
public sealed class ServerRestartOperations(ScheduledServerRestart restart, AdminOperationExecutor executor)
{
    /// <summary>Announces the restart to all players and restarts the server when the countdown is over.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The time of the restart.</returns>
    [AdminOperation(AdminRole.Administrator, ReadOnly = false)]
    [NotExposedToAgents("It disconnects every player and restarts the whole server. Only an administrator decides that in the panel.")]
    public ValueTask<JsonObject> ScheduleRestartAsync(CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Administrator,
            "server_schedule_restart",
            new { countdownSeconds = (int)restart.Countdown.TotalSeconds },
            async actor =>
            {
                bool scheduled;
                try
                {
                    scheduled = await restart.ScheduleAsync(actor.Name, cancellationToken).ConfigureAwait(false);
                }
                catch (InvalidOperationException ex)
                {
                    throw new AdminOperationException(ex.Message, AdminOperationErrorKind.Unavailable);
                }

                if (!scheduled)
                {
                    throw new AdminOperationException("A restart is already scheduled or running.", AdminOperationErrorKind.Conflict);
                }

                return AdminReadResult.From(new { restartAt = restart.Status.RestartAt });
            },
            cancellationToken);

    /// <summary>Cancels the countdown of the restart and tells the players about it.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether a countdown was canceled.</returns>
    [AdminOperation(AdminRole.Administrator, ReadOnly = false)]
    [NotExposedToAgents("It belongs to the restart, which agents can't schedule.")]
    public ValueTask<JsonObject> CancelRestartAsync(CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Administrator,
            "server_cancel_restart",
            new { },
            async actor =>
            {
                if (!await restart.CancelAsync(actor.Name, cancellationToken).ConfigureAwait(false))
                {
                    throw new AdminOperationException("No restart counts down, or it is already running.", AdminOperationErrorKind.Conflict);
                }

                return AdminReadResult.From(new { canceled = true });
            },
            cancellationToken);
}
