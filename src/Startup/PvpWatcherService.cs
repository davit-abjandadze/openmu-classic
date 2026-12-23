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

/// <summary>Exports summaries over a private Unix socket in the existing control mount.</summary>
/// <param name="logger">Operator diagnostics without combat data.</param>
internal sealed class PvpWatcherService(ILogger<PvpWatcherService> logger) : BackgroundService
{
    private const string ControlDirectory = "/app/control";
    private const string Prefix = "pvp-";

    /// <summary>The control directory is mounted from the host, so the fights also outlast a new container.</summary>
    private const string FightsDirectory = ControlDirectory + "/pvp-fights";

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("OLDMU_WATCHER") != "true")
        {
            return;
        }

        var watcher = new PvpWatcher(TimeProvider.System);
        var path = Path.Combine(ControlDirectory, $"{Prefix}{Guid.NewGuid():N}.sock");
        try
        {
            RemoveStaleSockets();
            var outbox = new PvpOutbox(TimeProvider.System, FightsDirectory);
            var isUnsavedReported = false;
            using var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(new UnixDomainSocketEndPoint(path));
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            listener.Listen(1);
            PvpWatcher.Current = watcher;
            var accept = listener.AcceptAsync(stoppingToken).AsTask();
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                foreach (var fight in watcher.Drain())
                {
                    outbox.Append(fight);
                }

                outbox.Tick();
                if (outbox.HasUnsaved && !isUnsavedReported)
                {
                    isUnsavedReported = true;
                    logger.LogWarning("PvP fights can't be saved in {Folder}. They would be lost with a restart.", FightsDirectory);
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
                    var bytes = outbox.Read(new Guid(cursor.AsSpan(0, 16)), System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(cursor.AsSpan(16)), watcher.Errors, watcher.Discarded);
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
            // Normal shutdown.
        }
        catch (Exception)
        {
            logger.LogWarning("PvP observation stopped. Check the control directory permissions.");
        }
        finally
        {
            PvpWatcher.Current = null;
            TryDelete(path);
        }
    }

    /// <summary>Sockets of earlier boots stay in the mounted folder after a crash or a container restart.</summary>
    private static void RemoveStaleSockets()
    {
        foreach (var stale in Directory.EnumerateFiles(ControlDirectory, $"{Prefix}*.sock"))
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
}
