using System.Text.Json;

namespace OldMu.Site;

// Share a short cache across visitors instead of scanning every channel per request.
internal sealed class BossBoard(IConfiguration configuration)
{
    private readonly string _directory = configuration["Site:BossDirectory"] ?? Path.Combine("Olympiad", "public");
    private readonly SemaphoreSlim _gate = new(1);
    private Snapshot[] _channels = [];
    private DateTimeOffset _refreshAt;

    internal sealed record Boss(string Name, string Map, bool Alive, long? Respawn);
    internal sealed record Snapshot(byte Channel, long Updated, Boss[] Bosses);

    internal async Task<Snapshot[]> ReadAsync(CancellationToken token)
    {
        await _gate.WaitAsync(token);
        try
        {
            var now = DateTimeOffset.UtcNow;
            if (now < _refreshAt)
            {
                return _channels;
            }

            var channels = new List<Snapshot>();
            try
            {
                foreach (var file in Directory.EnumerateFiles(_directory, "bosses-*.json"))
                {
                    try
                    {
                        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                        var data = await JsonSerializer.DeserializeAsync<Snapshot>(stream, JsonSerializerOptions.Web, token);
                        if (data is { Bosses.Length: > 0 } && Path.GetFileName(file) == $"bosses-{data.Channel}.json"
                            && data.Updated > now.AddSeconds(-25).ToUnixTimeMilliseconds()
                            && data.Updated <= now.AddSeconds(5).ToUnixTimeMilliseconds())
                        {
                            channels.Add(data);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
                    {
                        // One unreadable channel must not hide the others.
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The shared volume may not be mounted yet.
            }

            _channels = channels.OrderBy(c => c.Channel).ToArray();
            _refreshAt = now.AddSeconds(2);
            return _channels;
        }
        finally
        {
            _gate.Release();
        }
    }
}
