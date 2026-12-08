namespace OldMu.Launcher;

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

/// <summary>
/// Replaces the launcher by a newer release of the feed and starts that one instead.
/// </summary>
/// <remarks>
/// The release is described by the signed <see cref="ReleaseFile"/>, which launchers before 1.1.0 don't read:
/// they keep working with the client feed alone, and their players have to replace the launcher once by hand.
/// A running executable can't be overwritten on Windows, but it can be renamed, so the running launcher moves
/// itself to <c>.old</c>, puts the new one in its place and starts it. The next launcher deletes the <c>.old</c> file.
/// </remarks>
internal static class LauncherUpdater
{
    private const string ReleaseFile = "launcher-release.json";

    /// <summary>
    /// Gets the path of the running launcher if it can replace itself. Only the published single-file launcher
    /// can, which has no assembly file of its own: a development build runs from a DLL next to the executable,
    /// or even inside <c>dotnet.exe</c>.
    /// </summary>
    private static string? ExecutablePath
    {
        [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = "The empty location is what identifies the single-file launcher.")]
        get => string.IsNullOrEmpty(typeof(LauncherUpdater).Assembly.Location) ? Environment.ProcessPath : null;
    }

    /// <summary>
    /// Deletes the launcher which the last update replaced. It may still be closing, so this retries for a while.
    /// </summary>
    public static async Task CleanUpAsync()
    {
        if (ExecutablePath is not { } path)
        {
            return;
        }

        var old = path + ".old";
        for (var attempt = 0; attempt < 20 && File.Exists(old); attempt++)
        {
            try
            {
                File.Delete(old);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(500).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Installs the launcher release of the feed if it's newer than the running launcher, and starts it.
    /// </summary>
    /// <returns><c>true</c> if the new launcher was started, so this one has to close.</returns>
    public static async Task<bool> TryUpdateAsync(string website, IProgress<string> progress)
    {
        if (ExecutablePath is not { } path)
        {
            return false;
        }

        var feed = ReleaseFeed.Of(website);
        if (await ReleaseFeed.ReadAsync(feed, ReleaseFile, optional: true).ConfigureAwait(false) is not { } payload)
        {
            return false;
        }

        var release = JsonSerializer.Deserialize<Release>(payload);
        if (release is null || !Version.TryParse(release.Version, out var parsed) || !ReleaseFeed.IsHash(release.Sha256))
        {
            throw new InvalidDataException("Invalid launcher release.");
        }

        var version = new Version(parsed.Major, parsed.Minor, Math.Max(parsed.Build, 0));
        if (version <= VersionOf(path))
        {
            return false;
        }

        progress.Report($"Updating the launcher to {version}...");
        var fresh = path + ".new";
        var old = path + ".old";
        try
        {
            await ReleaseFeed.DownloadAsync(feed, release.Sha256, fresh).ConfigureAwait(false);

            // Otherwise a release with a wrong version number would be installed again at every start.
            if (VersionOf(fresh) != version)
            {
                throw new InvalidDataException("The launcher release doesn't have the version it announces.");
            }

            File.Move(path, old, true);
            try
            {
                File.Move(fresh, path);
            }
            catch (Exception)
            {
                File.Move(old, path);
                throw;
            }
        }
        finally
        {
            TryDelete(fresh);
        }

        Process.Start(new ProcessStartInfo(path) { WorkingDirectory = Path.GetDirectoryName(path)!, UseShellExecute = false });
        return true;
    }

    private static Version VersionOf(string file)
    {
        var info = FileVersionInfo.GetVersionInfo(file);
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left behind; the next update overwrites it.
        }
    }

    private sealed record Release(string Version, string Sha256);
}
