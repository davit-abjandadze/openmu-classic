// <copyright file="ServerRestartFailure.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Services;

/// <summary>
/// The reason why the last announced restart didn't happen.
/// </summary>
public enum ServerRestartFailure
{
    /// <summary>
    /// Nothing failed.
    /// </summary>
    None,

    /// <summary>
    /// The request file couldn't be written into the shared directory.
    /// </summary>
    RequestNotWritten,

    /// <summary>
    /// The helper of the host didn't pick up the request in time, so it was withdrawn.
    /// </summary>
    HostDidNotRespond,

    /// <summary>
    /// The helper of the host picked up the request, but reported that it couldn't restart the server.
    /// </summary>
    HostFailed,

    /// <summary>
    /// The helper of the host picked up the request, but the server kept running.
    /// </summary>
    HostDidNotRestart,
}
