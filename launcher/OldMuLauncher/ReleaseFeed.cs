namespace OldMu.Launcher;

using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

/// <summary>
/// The update feed below <c>/updates/</c> of the website: release files signed with the key of the server,
/// and downloads named by the SHA-256 of their content.
/// </summary>
internal static class ReleaseFeed
{
    private const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAElHJtou/Rbt4syF3ceMc3J2m3s9S9ZTdanl98anPF7QfcBbpqX0xGf/Cgdp59DopA1E0mA6HQDTv61Q8xObxOaw==";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(5) };

    public static Uri Of(string website) => new(new Uri(website), "/updates/");

    /// <summary>
    /// Reads a signed release file and returns its payload after checking the signature.
    /// </summary>
    /// <returns>The payload, or <c>null</c> if the file is <paramref name="optional"/> and the feed doesn't have it.</returns>
    public static async Task<byte[]?> ReadAsync(Uri feed, string name, bool optional)
    {
        using var response = await Client.GetAsync(new Uri(feed, name)).ConfigureAwait(false);
        if (optional && response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        var envelope = JsonSerializer.Deserialize<Envelope>(json) ?? throw new InvalidDataException("Empty release.");
        using var signer = ECDsa.Create();
        signer.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKey), out _);
        if (!signer.VerifyData(envelope.Payload, envelope.Signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
        {
            throw new InvalidDataException("Invalid release signature.");
        }

        return envelope.Payload;
    }

    /// <summary>
    /// Downloads the file with the SHA-256 <paramref name="hash"/> to <paramref name="target"/>.
    /// </summary>
    public static async Task DownloadAsync(Uri feed, string hash, string target)
    {
        using (var download = await Client.GetStreamAsync(new Uri(feed, hash + ".bin")).ConfigureAwait(false))
        using (var output = File.Create(target))
        {
            await download.CopyToAsync(output).ConfigureAwait(false);
        }

        if (!Matches(target, hash))
        {
            throw new InvalidDataException("Downloaded file failed verification.");
        }
    }

    public static bool IsHash(string? hash) => hash is { Length: 64 } && hash.All(Uri.IsHexDigit);

    public static bool Matches(string file, string expected)
    {
        // A running game may hold its files open, so reading denies it no access.
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(expected, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record Envelope(byte[] Payload, byte[] Signature);
}
