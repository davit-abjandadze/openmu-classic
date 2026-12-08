// <copyright file="ServerRestartState.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Services;

/// <summary>
/// The state of a restart which the admin panel announced.
/// </summary>
public enum ServerRestartState
{
    /// <summary>
    /// No restart is scheduled.
    /// </summary>
    Idle,

    /// <summary>
    /// The restart is announced and counts down.
    /// </summary>
    CountingDown,

    /// <summary>
    /// The countdown is over and the host was asked to restart the server.
    /// </summary>
    Restarting,
}
