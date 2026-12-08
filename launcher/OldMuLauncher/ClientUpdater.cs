namespace OldMu.Launcher;

using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

internal static class ClientUpdater
{
    private const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAElHJtou/Rbt4syF3ceMc3J2m3s9S9ZTdanl98anPF7QfcBbpqX0xGf/Cgdp59DopA1E0mA6HQDTv61Q8xObxOaw==";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(5) };

    internal const string PendingFile = ".oldmu-update-pending";

    /// <summary>
    /// Brings the client in <paramref name="root"/> to the signed release of the feed.
    /// </summary>
    /// <returns>The number of replaced files.</returns>
    public static async Task<int> ApplyAsync(string website, string root, IProgress<string> progress)
    {
        var feed = FeedOf(website);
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
                if (File.Exists(target) && Matches(target, hash))
                {
                    continue;
                }

                progress.Report($"Downloading {relative}");
                var blob = Path.Combine(stage.FullName, hash);
                if (!File.Exists(blob))
                {
                    using var download = await Client.GetStreamAsync(new Uri(feed, hash + ".bin")).ConfigureAwait(false);
                    using (var output = File.Create(blob))
                    {
                        await download.CopyToAsync(output).ConfigureAwait(false);
                    }

                    if (!Matches(blob, hash))
                    {
                        throw new InvalidDataException("Downloaded file failed verification.");
                    }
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
        var feed = FeedOf(website);
        using var updateLock = Lock(root);
        var files = await LoadReleaseAsync(feed).ConfigureAwait(false);
        return files.All(file => TargetOf(root, file.Key) is var target && File.Exists(target) && Matches(target, file.Value));
    }

    private static Uri FeedOf(string website) => new(new Uri(website), "/updates/");

    /// <summary>
    /// Keeps a second launcher from checking or changing the client at the same time.
    /// </summary>
    private static FileStream Lock(string root) => new(Path.Combine(root, ".oldmu-update-lock"), FileMode.OpenOrCreate,
        FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

    private static async Task<Dictionary<string, string>> LoadReleaseAsync(Uri feed)
    {
        var json = await Client.GetByteArrayAsync(new Uri(feed, "manifest.json")).ConfigureAwait(false);
        var envelope = JsonSerializer.Deserialize<Envelope>(json) ?? throw new InvalidDataException("Empty release.");
        using var signer = ECDsa.Create();
        signer.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKey), out _);
        if (!signer.VerifyData(envelope.Payload, envelope.Signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
        {
            throw new InvalidDataException("Invalid release signature.");
        }

        var files = JsonSerializer.Deserialize<Dictionary<string, string>>(envelope.Payload)
            ?? throw new InvalidDataException("Missing release files.");
        foreach (var (relative, hash) in files)
        {
            if (relative.Split('/').Any(part => part.Length == 0 || part is "." or ".." || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                || hash.Length != 64 || !hash.All(Uri.IsHexDigit))
            {
                throw new InvalidDataException("Invalid release file.");
            }
        }

        return files;
    }

    private static string TargetOf(string root, string relative) => Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));

    private static bool Matches(string file, string expected)
    {
        // A running game may hold its files open, so reading denies it no access.
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(expected, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record Envelope(byte[] Payload, byte[] Signature);
}
