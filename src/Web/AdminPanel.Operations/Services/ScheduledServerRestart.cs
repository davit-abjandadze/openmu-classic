// <copyright file="ScheduledServerRestart.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Services;

using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.GameLogic.Properties;
using MUnique.OpenMU.Interfaces;
using Nito.AsyncEx;

/// <summary>
/// Announces a restart to the players, counts it down and then asks the host to restart the server.
/// </summary>
/// <remarks>
/// The panel talks to the helper of the host through files in <see cref="ServerRestartSettings.RequestDirectory"/>:
/// when the countdown is over, the panel writes <see cref="RequestFileName"/>. The helper takes the file away
/// as soon as it sees it, backs up the database and recreates the container, which stops this process.
/// When the helper can't restart the server, it writes the reason into <see cref="FailureFileName"/>.
/// </remarks>
public sealed class ScheduledServerRestart : IDisposable
{
    /// <summary>
    /// The name of the file which asks the helper of the host for the restart.
    /// </summary>
    internal const string RequestFileName = "restart-request";

    /// <summary>
    /// The name of the file in which the helper of the host reports why it couldn't restart the server.
    /// </summary>
    internal const string FailureFileName = "restart-failed";

    /// <summary>
    /// The longest text of the helper which the panel shows.
    /// </summary>
    private const int MaximumFailureDetailLength = 500;

    /// <summary>
    /// The remaining times at which the restart is announced again. The first announcement is sent when the restart is scheduled.
    /// </summary>
    private static readonly TimeSpan[] AnnouncementMarks =
    [
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(3),
        TimeSpan.FromMinutes(1),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromSeconds(10),
    ];

    private readonly IServerProvider _servers;
    private readonly ServerRestartSettings _settings;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ScheduledServerRestart> _logger;
    private readonly AsyncLock _lock = new();
    private readonly CancellationTokenSource _disposeCts = new();

    private ServerRestartStatus _status = ServerRestartStatus.Idle;
    private int _nextMarkIndex;
    private bool _isPickedUp;
    private DateTimeOffset _hostDeadline;
    private bool _isLoopRunning;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScheduledServerRestart"/> class.
    /// </summary>
    /// <param name="servers">The servers, of which the game servers get the announcements.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="timeProvider">The time provider.</param>
    /// <param name="logger">The logger.</param>
    public ScheduledServerRestart(IServerProvider servers, ServerRestartSettings settings, TimeProvider timeProvider, ILogger<ScheduledServerRestart> logger)
    {
        this._servers = servers;
        this._settings = settings;
        this._timeProvider = timeProvider;
        this._logger = logger;
    }

    /// <summary>
    /// Occurs when <see cref="Status"/> changed.
    /// </summary>
    public event EventHandler? StatusChanged;

    /// <summary>
    /// Gets a value indicating whether the host of this server has a helper which carries out the restart.
    /// </summary>
    public bool IsAvailable => !string.IsNullOrWhiteSpace(this._settings.RequestDirectory);

    /// <summary>
    /// Gets the time between the first announcement and the restart.
    /// </summary>
    public TimeSpan Countdown => this._settings.Countdown;

    /// <summary>
    /// Gets the current status.
    /// </summary>
    public ServerRestartStatus Status => this._status;

    /// <summary>
    /// Gets or sets the interval in which the countdown is checked. Tests make it long to tick by hand.
    /// </summary>
    internal TimeSpan LoopInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Announces the restart to all players and starts the countdown.
    /// </summary>
    /// <param name="requestedBy">The name of the admin who asks for the restart.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>true</c>, if the restart was scheduled; <c>false</c>, if one is already scheduled.</returns>
    /// <exception cref="InvalidOperationException">The host has no helper which could carry out the restart.</exception>
    public async ValueTask<bool> ScheduleAsync(string requestedBy, CancellationToken cancellationToken)
    {
        var directory = this.GetRequestDirectory();
        using (await this._lock.LockAsync(cancellationToken).ConfigureAwait(false))
        {
            if (this._status.State != ServerRestartState.Idle)
            {
                return false;
            }

            // Leftovers of an earlier attempt must neither trigger nor fail this restart.
            this.TryDelete(Path.Combine(directory, RequestFileName));
            this.TryDelete(Path.Combine(directory, FailureFileName));

            var countdown = this._settings.Countdown;
            this._nextMarkIndex = Array.FindIndex(AnnouncementMarks, mark => mark < countdown);
            if (this._nextMarkIndex < 0)
            {
                this._nextMarkIndex = AnnouncementMarks.Length;
            }

            this._isPickedUp = false;
            this.SetStatus(new ServerRestartStatus(ServerRestartState.CountingDown, this._timeProvider.GetUtcNow() + countdown, requestedBy, ServerRestartFailure.None, null));
            this._logger.LogWarning("{Admin} scheduled a server restart in {Countdown}.", requestedBy, countdown);
            await this.AnnounceAsync(FormatRemainingTime(countdown)).ConfigureAwait(false);
            this.EnsureLoop();
            return true;
        }
    }

    /// <summary>
    /// Cancels the countdown and tells the players about it.
    /// </summary>
    /// <param name="canceledBy">The name of the admin who cancels the restart.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>true</c>, if the countdown was canceled; <c>false</c>, if no countdown was running.</returns>
    public async ValueTask<bool> CancelAsync(string canceledBy, CancellationToken cancellationToken)
    {
        using (await this._lock.LockAsync(cancellationToken).ConfigureAwait(false))
        {
            if (this._status.State != ServerRestartState.CountingDown)
            {
                return false;
            }

            this.SetStatus(new ServerRestartStatus(ServerRestartState.Idle, null, this._status.RequestedBy, ServerRestartFailure.None, null));
            this._logger.LogWarning("{Admin} canceled the server restart.", canceledBy);
            await this.AnnounceAsync(GetMessage(nameof(PlayerMessage.ServerRestartCanceled))).ConfigureAwait(false);
            return true;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        this._disposeCts.Cancel();
        this._disposeCts.Dispose();
    }

    /// <summary>
    /// Advances the countdown, or watches the host after it was asked to restart the server.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>true</c>, if there is something left to do; <c>false</c>, if nothing is scheduled.</returns>
    internal async ValueTask<bool> TickAsync(CancellationToken cancellationToken)
    {
        using (await this._lock.LockAsync(cancellationToken).ConfigureAwait(false))
        {
            switch (this._status.State)
            {
                case ServerRestartState.CountingDown:
                    await this.CountDownAsync(cancellationToken).ConfigureAwait(false);
                    return true;
                case ServerRestartState.Restarting:
                    await this.WatchHostAsync(cancellationToken).ConfigureAwait(false);
                    return true;
                default:
                    this._isLoopRunning = false;
                    return false;
            }
        }
    }

    /// <summary>
    /// Gets a neutral text of the announcements.
    /// </summary>
    /// <remarks>
    /// A global message reaches every player with the same text, so the announcements use the
    /// neutral texts instead of the culture of each player.
    /// </remarks>
    private static string GetMessage(string name)
        => PlayerMessage.ResourceManager.GetString(name, CultureInfo.InvariantCulture) ?? name;

    private static string FormatRemainingTime(TimeSpan remaining)
    {
        var seconds = (int)Math.Round(remaining.TotalSeconds);
        if (seconds == 60)
        {
            return GetMessage(nameof(PlayerMessage.ServerRestartInOneMinute));
        }

        if (seconds > 60 && seconds % 60 == 0)
        {
            return string.Format(CultureInfo.InvariantCulture, GetMessage(nameof(PlayerMessage.ServerRestartInMinutesFormat)), seconds / 60);
        }

        return string.Format(CultureInfo.InvariantCulture, GetMessage(nameof(PlayerMessage.ServerRestartInSecondsFormat)), seconds);
    }

    private string GetRequestDirectory()
    {
        var directory = this._settings.RequestDirectory;
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new InvalidOperationException($"The restart needs a helper on the host and the directory it watches in {ServerRestartSettings.SectionName}:{nameof(ServerRestartSettings.RequestDirectory)}.");
        }

        if (!Directory.Exists(directory))
        {
            throw new InvalidOperationException($"The directory {directory}, which the helper of the host watches, doesn't exist.");
        }

        return directory;
    }

    private async ValueTask CountDownAsync(CancellationToken cancellationToken)
    {
        var remaining = this._status.RestartAt!.Value - this._timeProvider.GetUtcNow();
        if (remaining <= TimeSpan.Zero)
        {
            await this.RequestRestartAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        // When a tick came late, only the latest of the passed marks is announced.
        var dueMark = TimeSpan.Zero;
        while (this._nextMarkIndex < AnnouncementMarks.Length && AnnouncementMarks[this._nextMarkIndex] >= remaining)
        {
            dueMark = AnnouncementMarks[this._nextMarkIndex];
            this._nextMarkIndex++;
        }

        if (dueMark > TimeSpan.Zero)
        {
            await this.AnnounceAsync(FormatRemainingTime(dueMark)).ConfigureAwait(false);
        }
    }

    private async ValueTask RequestRestartAsync(CancellationToken cancellationToken)
    {
        await this.AnnounceAsync(GetMessage(nameof(PlayerMessage.ServerRestartNow))).ConfigureAwait(false);
        var now = this._timeProvider.GetUtcNow();
        try
        {
            var path = Path.Combine(this.GetRequestDirectory(), RequestFileName);
            var temporaryPath = path + ".tmp";
            var content = JsonSerializer.Serialize(new { requestedBy = this._status.RequestedBy, requestedAt = now });
            await File.WriteAllTextAsync(temporaryPath, content, cancellationToken).ConfigureAwait(false);

            // The helper must never see a half written request.
            File.Move(temporaryPath, path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            this._logger.LogError(ex, "The restart request couldn't be written.");
            await this.FailAsync(ServerRestartFailure.RequestNotWritten, ex.Message).ConfigureAwait(false);
            return;
        }

        this._isPickedUp = false;
        this._hostDeadline = now + this._settings.HostResponseTimeout;
        this.SetStatus(this._status with { State = ServerRestartState.Restarting });
        this._logger.LogWarning("Asked the host to restart the server.");
    }

    private async ValueTask WatchHostAsync(CancellationToken cancellationToken)
    {
        var directory = this._settings.RequestDirectory!;
        var requestPath = Path.Combine(directory, RequestFileName);
        var failurePath = Path.Combine(directory, FailureFileName);
        if (File.Exists(failurePath))
        {
            string? detail;
            try
            {
                detail = (await File.ReadAllTextAsync(failurePath, cancellationToken).ConfigureAwait(false)).Trim();
                if (detail.Length > MaximumFailureDetailLength)
                {
                    detail = detail[..MaximumFailureDetailLength];
                }
            }
            catch (IOException ex)
            {
                detail = ex.Message;
            }

            this.TryDelete(failurePath);
            this.TryDelete(requestPath);
            await this.FailAsync(ServerRestartFailure.HostFailed, detail).ConfigureAwait(false);
            return;
        }

        var now = this._timeProvider.GetUtcNow();
        if (!this._isPickedUp)
        {
            if (!File.Exists(requestPath))
            {
                this._isPickedUp = true;
                this._hostDeadline = now + this._settings.ShutdownTimeout;
                this._logger.LogInformation("The host picked up the restart request.");
            }
            else if (now >= this._hostDeadline)
            {
                // Withdraw it, so that a helper which starts later doesn't restart the server unannounced.
                this.TryDelete(requestPath);
                await this.FailAsync(ServerRestartFailure.HostDidNotRespond, null).ConfigureAwait(false);
            }

            return;
        }

        if (now >= this._hostDeadline)
        {
            await this.FailAsync(ServerRestartFailure.HostDidNotRestart, null).ConfigureAwait(false);
        }
    }

    private async ValueTask FailAsync(ServerRestartFailure failure, string? detail)
    {
        this.SetStatus(new ServerRestartStatus(ServerRestartState.Idle, null, this._status.RequestedBy, failure, detail));
        this._logger.LogError("The server restart didn't happen: {Failure} {Detail}", failure, detail);
        await this.AnnounceAsync(GetMessage(nameof(PlayerMessage.ServerRestartPostponed))).ConfigureAwait(false);
    }

    private async ValueTask AnnounceAsync(string message)
    {
        foreach (var server in this._servers.Servers.OfType<IGameServer>().Where(s => s.ServerState == ServerState.Started).ToList())
        {
            try
            {
                await server.SendGlobalMessageAsync(message, MessageType.GoldenCenter).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // One unreachable game server must not keep the others from getting the announcement.
                this._logger.LogError(ex, "The restart couldn't be announced on game server {ServerId}.", server.Id);
            }
        }
    }

    private void SetStatus(ServerRestartStatus status)
    {
        this._status = status;
        this.StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private void EnsureLoop()
    {
        if (this._isLoopRunning)
        {
            return;
        }

        this._isLoopRunning = true;
        var cancellationToken = this._disposeCts.Token;
        _ = Task.Run(() => this.RunLoopAsync(cancellationToken), cancellationToken);
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(this.LoopInterval, this._timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                try
                {
                    if (!await this.TickAsync(cancellationToken).ConfigureAwait(false))
                    {
                        return;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // The next tick tries again; a dead loop would leave the countdown hanging.
                    this._logger.LogError(ex, "The countdown of the server restart failed.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The panel shuts down.
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this._logger.LogWarning(ex, "{Path} couldn't be deleted.", path);
        }
    }
}
