// <copyright file="PvpWatcherService.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Startup;

using System.IO;
using System.Net.Sockets;
using System.Threading;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.GameLogic.PvP;

/// <summary>Exports the summaries of the fights and hunts over private Unix sockets in the existing control mount.</summary>
/// <param name="logger">Operator diagnostics without combat data.</param>
internal sealed class PvpWatcherService(ILogger<PvpWatcherService> logger) : BackgroundService
{
    /// <summary>The control directory is mounted from the host, so the summaries also outlast a new container.</summary>
    private const string ControlDirectory = "/app/control";

    /// <summary>The most encoded hunts to keep. That's about a week without a receiver; a hunt takes about 2 KB.</summary>
    private const long HuntsLimit = 64 * 1024 * 1024;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("OLDMU_WATCHER") != "true")
        {
            return;
        }

        var fights = new PvpWatcher(TimeProvider.System);
        var hunts = new PveWatcher(TimeProvider.System);

        // Two channels, so that neither the amount nor a failure of the hunts touches the fights.
        await Task.WhenAll(
            this.ExportAsync(
                "pvp",
                () => new PvpOutbox(TimeProvider.System, ControlDirectory + "/pvp-fights"),
                isActive => PvpWatcher.Current = isActive ? fights : null,
                _ => fights.Drain(),
                () => (fights.Errors, fights.Discarded),
                stoppingToken),
            this.ExportAsync(
                "pve",
                () => new PvpOutbox(TimeProvider.System, ControlDirectory + "/pve-hunts", HuntsLimit),
                isActive => PveWatcher.Current = isActive ? hunts : null,
                hunts.Drain,
                () => (hunts.Errors, 0),
                stoppingToken)).ConfigureAwait(false);
    }

    /// <summary>Sockets of earlier boots stay in the mounted folder after a crash or a container restart.</summary>
    private static void RemoveStaleSockets(string name)
    {
        foreach (var stale in Directory.EnumerateFiles(ControlDirectory, $"{name}-*.sock"))
        {
            TryDelete(stale);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The receiver skips sockets nobody listens on.
        }
    }

    /// <summary>Offers the summaries of one observer on a socket of its own until the server stops.</summary>
    /// <param name="name">Begin of the name of the socket.</param>
    /// <param name="createOutbox">Opens the outbox, which reads its folder.</param>
    /// <param name="setActive">Starts or ends the observation.</param>
    /// <param name="drain">Takes the completed summaries; with <c>true</c> also the ones which are still running.</param>
    /// <param name="getLosses">Gets the failed observations and the discarded summaries.</param>
    /// <param name="stoppingToken">Triggered when the server stops.</param>
    private async Task ExportAsync(string name, Func<PvpOutbox> createOutbox, Action<bool> setActive, Func<bool, IEnumerable<object>> drain, Func<(long Errors, long Discarded)> getLosses, CancellationToken stoppingToken)
    {
        var path = Path.Combine(ControlDirectory, $"{name}-{Guid.NewGuid():N}.sock");
        PvpOutbox? outbox = null;
        try
        {
            RemoveStaleSockets(name);
            outbox = createOutbox();
            var isUnsavedReported = false;
            using var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(new UnixDomainSocketEndPoint(path));
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            listener.Listen(1);
            setActive(true);
            var accept = listener.AcceptAsync(stoppingToken).AsTask();
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                foreach (var summary in drain(false))
                {
                    outbox.Append(summary);
                }

                outbox.Tick();
                if (outbox.HasUnsaved && !isUnsavedReported)
                {
                    isUnsavedReported = true;
                    logger.LogWarning("The {Name} summaries can't be saved in {Folder}. They would be lost with a restart.", name, ControlDirectory);
                }

                if (!accept.IsCompleted)
                {
                    continue;
                }

                using var client = await accept.ConfigureAwait(false);
                accept = listener.AcceptAsync(stoppingToken).AsTask();
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    timeout.CancelAfter(TimeSpan.FromSeconds(3));
                    using var stream = new NetworkStream(client);
                    var cursor = new byte[24];
                    await stream.ReadExactlyAsync(cursor, timeout.Token).ConfigureAwait(false);
                    var (errors, discarded) = getLosses();
                    var bytes = outbox.Read(new Guid(cursor.AsSpan(0, 16)), System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(cursor.AsSpan(16)), errors, discarded);
                    await stream.WriteAsync(bytes, timeout.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException)
                {
                    // A disconnected reader retries with its last committed cursor.
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown: what is running until now is offered after the start.
            foreach (var summary in drain(true))
            {
                outbox?.Append(summary);
            }
        }
        catch (Exception)
        {
            logger.LogWarning("The {Name} observation stopped. Check the control directory permissions.", name);
        }
        finally
        {
            setActive(false);
            TryDelete(path);
        }
    }
}
