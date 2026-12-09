namespace OldMu.Launcher;

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

/// <summary>
/// Starts the game client and checks whether a server is reachable.
/// </summary>
public static class GameStarter
{
    private const int ProcessQueryLimitedInformation = 0x1000;

    /// <summary>
    /// Starts the client with <c>connect /u&lt;ip&gt; /p&lt;port&gt;</c>, which the client uses instead of its own config.
    /// </summary>
    /// <returns>An error message, or <c>null</c> when the client was started.</returns>
    public static string? Start(LauncherSettings settings)
    {
        var exe = settings.ClientFullPath;
        if (!File.Exists(exe))
        {
            return $"Client not found: {exe}";
        }

        var server = settings.Server;
        if (ResolveHost(server.Host) is not { } ip)
        {
            return $"Server address '{server.Host}' could not be resolved.";
        }

        var startInfo = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Path.GetDirectoryName(exe)!,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("connect");
        startInfo.ArgumentList.Add($"/u{ip}");
        startInfo.ArgumentList.Add($"/p{server.Port}");

        try
        {
            Process.Start(startInfo);
            return null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return $"The client could not be started: {ex.Message}";
        }
    }

    /// <summary>
    /// Checks whether the client <paramref name="exe"/> runs, started from this very file.
    /// </summary>
    /// <remarks>
    /// Other programs may be called Main.exe too, like the client of a second installation,
    /// and must not keep this installation from updating.
    /// A process whose path can't be read counts as running, so that the files of a running client are never replaced.
    /// </remarks>
    public static bool IsRunning(string exe)
    {
        var running = false;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
        {
            using (process)
            {
                running |= GetImagePath(process.Id) is not { } path || string.Equals(path, exe, StringComparison.OrdinalIgnoreCase);
            }
        }

        return running;
    }

    /// <summary>
    /// Checks if the connect server accepts connections.
    /// </summary>
    public static async Task<bool> IsOnlineAsync(ServerEntry server, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            using var client = new TcpClient();
            await client.ConnectAsync(server.Host, server.Port, timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or ArgumentException)
        {
            return false;
        }
    }

    private static string? GetImagePath(int processId)
    {
        // The limited right is granted for elevated processes as well, which Process.MainModule can't read.
        using var process = OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (process.IsInvalid)
        {
            return null;
        }

        var path = new char[32768];
        var length = path.Length;
        return QueryFullProcessImageName(process, 0, path, ref length) ? new string(path, 0, length) : null;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(int desiredAccess, bool inheritHandle, int processId);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags, [Out] char[] path, ref int length);

    private static string? ResolveHost(string host)
    {
        if (!IPAddress.TryParse(host, out var address))
        {
            try
            {
                address = Dns.GetHostAddresses(host).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            }
            catch (SocketException)
            {
                return null;
            }
        }

        // The game client refuses 127.0.0.1, any other loopback address works.
        return address is null ? null
            : address.Equals(IPAddress.Loopback) ? "127.127.127.127"
            : address.ToString();
    }
}
