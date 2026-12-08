// <copyright file="ServerRestartSettings.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Services;

/// <summary>
/// The settings of the restart which the admin panel announces to the players and
/// then asks the server host to carry out.
/// </summary>
/// <remarks>
/// A process can't replace itself with a newer version of its image, so the panel only
/// writes a request file into <see cref="RequestDirectory"/>. A helper of the server host
/// (see <c>deploy/oldmu/restart-helper.sh</c>) watches this directory and recreates the
/// container. Without a directory, the panel doesn't offer the restart.
/// </remarks>
public sealed class ServerRestartSettings
{
    /// <summary>
    /// The name of the configuration section of these settings.
    /// </summary>
    public const string SectionName = "AdminPanel:ServerRestart";

    /// <summary>
    /// Gets or sets the directory which the panel shares with the restart helper of the server host.
    /// </summary>
    public string? RequestDirectory { get; set; }

    /// <summary>
    /// Gets or sets the time between the first announcement and the restart.
    /// </summary>
    public TimeSpan Countdown { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets or sets how long the helper of the host may take to pick up the request,
    /// before the panel gives up and calls the restart off.
    /// </summary>
    public TimeSpan HostResponseTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets how long the server may keep running after the helper picked up the request,
    /// before the panel reports that the restart didn't happen.
    /// </summary>
    public TimeSpan ShutdownTimeout { get; set; } = TimeSpan.FromMinutes(5);
}
