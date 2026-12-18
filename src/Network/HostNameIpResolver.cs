// <copyright file="HostNameIpResolver.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Network;

using System.Net;
using System.Net.Sockets;

/// <summary>
/// Resolves the ip address by resolving a host name to get the <see cref="IPAddress"/> over DNS.
/// </summary>
/// <remarks>
/// A game server can't start its listeners without the address, so a temporary failure of the DNS server,
/// e.g. while the container starts, is retried a few times before the resolution fails.
/// </remarks>
public class HostNameIpResolver : IIpAddressResolver
{
    private static readonly TimeSpan[] DefaultRetryDelays = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8)];

    private readonly string _hostName;

    private readonly IReadOnlyList<TimeSpan> _retryDelays;

    /// <summary>
    /// Initializes a new instance of the <see cref="HostNameIpResolver"/> class.
    /// </summary>
    /// <param name="hostName">Name of the host.</param>
    public HostNameIpResolver(string hostName)
        : this(hostName, DefaultRetryDelays)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HostNameIpResolver"/> class.
    /// </summary>
    /// <param name="hostName">Name of the host.</param>
    /// <param name="retryDelays">The delays before the next attempts, when the DNS server fails temporarily.</param>
    public HostNameIpResolver(string hostName, IReadOnlyList<TimeSpan> retryDelays)
    {
        this._hostName = hostName;
        this._retryDelays = retryDelays;
    }

    /// <inheritdoc />
    public virtual async ValueTask<IPAddress> ResolveIPv4Async()
    {
        return await this.ResolveAsync().ConfigureAwait(false)
            ?? throw new InvalidOperationException("The host name could not be resolved.");
    }

    /// <summary>
    /// Gets the resolved IPv4, if available.
    /// </summary>
    /// <returns>The resolved IPv4.</returns>
    protected async ValueTask<IPAddress?> ResolveAsync()
    {
        if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
        {
            return null;
        }

        var hostEntry = await this.GetHostEntryWithRetriesAsync().ConfigureAwait(false);
        var ipAddress = hostEntry.AddressList
            .FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork
                                       && !IPAddress.IsLoopback(address));

        return ipAddress;
    }

    /// <summary>
    /// Gets the entry of a host from the DNS server.
    /// </summary>
    /// <param name="hostName">Name of the host.</param>
    /// <returns>The entry of the host.</returns>
    protected virtual async ValueTask<IPHostEntry> GetHostEntryAsync(string hostName)
    {
        return await Dns.GetHostEntryAsync(hostName).ConfigureAwait(false);
    }

    private async ValueTask<IPHostEntry> GetHostEntryWithRetriesAsync()
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await this.GetHostEntryAsync(this._hostName).ConfigureAwait(false);
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TryAgain && attempt < this._retryDelays.Count)
            {
                await Task.Delay(this._retryDelays[attempt]).ConfigureAwait(false);
            }
        }
    }
}
