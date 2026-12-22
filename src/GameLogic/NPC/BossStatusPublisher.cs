// <copyright file="BossStatusPublisher.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.NPC;

using System.IO;
using System.Text.Json;
using System.Threading;

/// <summary>Publishes the public /bosses list to the read-only website share for one channel.</summary>
/// <param name="directory">The directory shared with the website.</param>
internal sealed class BossStatusPublisher(string directory)
{
    private long _nextUpdate;
    private int _writing;

    /// <summary>Replaces the previous snapshot only when the new file is complete.</summary>
    /// <param name="directory">The shared public directory.</param>
    /// <param name="channel">The game server number.</param>
    /// <param name="statuses">Public information without coordinates or player identities.</param>
    internal static async ValueTask WriteAsync(string directory, byte channel, IReadOnlyList<BossStatus> statuses)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"bosses-{channel}.json");
        var now = DateTimeOffset.UtcNow;
        var snapshot = new
        {
            channel,
            updated = now.ToUnixTimeMilliseconds(),
            bosses = statuses.Select(s => new
            {
                name = s.Name,
                map = s.MapName,
                alive = s.IsAlive,
                respawn = s.IsAlive ? (long?)null : (now + s.RespawnIn).ToUnixTimeMilliseconds(),
            }),
        };
        await File.WriteAllTextAsync(path + ".tmp", JsonSerializer.Serialize(snapshot)).ConfigureAwait(false);
        File.Move(path + ".tmp", path, true);
    }

    /// <summary>Skips overlapping ticks and throttles the scan of hosted maps.</summary>
    /// <param name="server">The channel to publish.</param>
    /// <param name="markers">The same instance that tracks kills for the map markers.</param>
    internal async ValueTask PublishAsync(IGameServerContext server, BossMapMarkersPlugIn markers)
    {
        if (Environment.TickCount64 < Volatile.Read(ref this._nextUpdate) || Interlocked.Exchange(ref this._writing, 1) != 0)
        {
            return;
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(directory))
            {
                var statuses = await markers.GetBossStatusesAsync(server).ConfigureAwait(false);
                await WriteAsync(directory, server.Id, statuses).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            server.LoggerFactory.CreateLogger<BossStatusPublisher>().LogWarning(ex, "Could not publish bosses for channel {Channel}", server.Id);
        }
        finally
        {
            Volatile.Write(ref this._nextUpdate, Environment.TickCount64 + 5000);
            Volatile.Write(ref this._writing, 0);
        }
    }
}
