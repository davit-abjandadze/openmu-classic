namespace OldMu.Launcher;

using System.Text.Json;

internal static class ClientUpdater
{
    internal const string PendingFile = ".oldmu-update-pending";

    /// <summary>
    /// Brings the client in <paramref name="root"/> to the signed release of the feed.
    /// </summary>
    /// <returns>The number of replaced files.</returns>
    public static async Task<int> ApplyAsync(string website, string root, IProgress<string> progress)
    {
        var feed = ReleaseFeed.Of(website);
        using var updateLock = Lock(root);
        var files = await LoadReleaseAsync(feed).ConfigureAwait(false);
        var stage = Directory.CreateTempSubdirectory("oldmu-update-");
        var pending = Path.Combine(root, PendingFile);
        var changes = new List<(string Blob, string Target)>();
        try
        {
            foreach (var (relative, hash) in files)
            {
                var target = TargetOf(root, relative);
                if (File.Exists(target) && ReleaseFeed.Matches(target, hash))
                {
                    continue;
                }

                progress.Report($"Downloading {relative}");
                var blob = Path.Combine(stage.FullName, hash);
                if (!File.Exists(blob))
                {
                    await ReleaseFeed.DownloadAsync(feed, hash, blob).ConfigureAwait(false);
                }

                changes.Add((blob, target));
            }

            if (changes.Count > 0)
            {
                File.WriteAllText(pending, string.Empty);
                foreach (var (blob, target) in changes)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    var temporary = target + ".oldmu-new";
                    File.Copy(blob, temporary, true);
                    File.Move(temporary, target, true);
                }
            }

            File.Delete(pending);
            return changes.Count;
        }
        finally
        {
            stage.Delete(true);
        }
    }

    /// <summary>
    /// Checks whether every file of the client in <paramref name="root"/> matches the signed release of the feed,
    /// without changing anything. Used while the game runs, whose files can't be replaced then.
    /// </summary>
    public static async Task<bool> IsCurrentAsync(string website, string root)
    {
        var feed = ReleaseFeed.Of(website);
        using var updateLock = Lock(root);
        var files = await LoadReleaseAsync(feed).ConfigureAwait(false);
        return files.All(file => TargetOf(root, file.Key) is var target && File.Exists(target) && ReleaseFeed.Matches(target, file.Value));
    }

    /// <summary>
    /// Keeps a second launcher from checking or changing the client at the same time.
    /// </summary>
    private static FileStream Lock(string root) => new(Path.Combine(root, ".oldmu-update-lock"), FileMode.OpenOrCreate,
        FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

    private static async Task<Dictionary<string, string>> LoadReleaseAsync(Uri feed)
    {
        var payload = await ReleaseFeed.ReadAsync(feed, "manifest.json", optional: false).ConfigureAwait(false)
            ?? throw new InvalidDataException("Missing release.");
        var files = JsonSerializer.Deserialize<Dictionary<string, string>>(payload)
            ?? throw new InvalidDataException("Missing release files.");
        foreach (var (relative, hash) in files)
        {
            if (relative.Split('/').Any(part => part.Length == 0 || part is "." or ".." || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                || !ReleaseFeed.IsHash(hash))
            {
                throw new InvalidDataException("Invalid release file.");
            }
        }

        return files;
    }

    private static string TargetOf(string root, string relative) => Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
}
