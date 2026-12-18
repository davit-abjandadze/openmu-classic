// <copyright file="HostNameIpResolverTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Network.Tests;

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

/// <summary>
/// Tests for <see cref="HostNameIpResolver"/>.
/// </summary>
[TestFixture]
public class HostNameIpResolverTests
{
    private static readonly IPAddress ResolvedAddress = IPAddress.Parse("192.0.2.10");

    /// <summary>
    /// Skips the tests on a machine without network, where the resolver doesn't ask the DNS server.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        Assume.That(NetworkInterface.GetIsNetworkAvailable(), Is.True, "the resolver needs a network");
    }

    /// <summary>
    /// Tests that the address is resolved when the DNS server fails temporarily before it answers.
    /// </summary>
    /// <returns>The async task.</returns>
    [Test]
    public async Task ResolvesAfterTemporaryFailuresAsync()
    {
        var resolver = new FailingResolver(SocketError.TryAgain, failures: 2);

        var address = await resolver.ResolveIPv4Async().ConfigureAwait(false);

        Assert.That(address, Is.EqualTo(ResolvedAddress));
        Assert.That(resolver.Attempts, Is.EqualTo(3));
    }

    /// <summary>
    /// Tests that the resolution fails when the DNS server still fails temporarily after the last retry.
    /// </summary>
    [Test]
    public void FailsAfterTheLastRetry()
    {
        var resolver = new FailingResolver(SocketError.TryAgain, failures: int.MaxValue);

        var exception = Assert.ThrowsAsync<SocketException>(async () => await resolver.ResolveIPv4Async().ConfigureAwait(false));

        Assert.That(exception!.SocketErrorCode, Is.EqualTo(SocketError.TryAgain));
        Assert.That(resolver.Attempts, Is.EqualTo(FailingResolver.RetryDelays.Length + 1));
    }

    /// <summary>
    /// Tests that an unknown host name isn't retried, because asking again gives the same answer.
    /// </summary>
    [Test]
    public void UnknownHostIsNotRetried()
    {
        var resolver = new FailingResolver(SocketError.HostNotFound, failures: int.MaxValue);

        var exception = Assert.ThrowsAsync<SocketException>(async () => await resolver.ResolveIPv4Async().ConfigureAwait(false));

        Assert.That(exception!.SocketErrorCode, Is.EqualTo(SocketError.HostNotFound));
        Assert.That(resolver.Attempts, Is.EqualTo(1));
    }

    /// <summary>
    /// A resolver which fails a number of times with an error before it answers.
    /// </summary>
    private sealed class FailingResolver : HostNameIpResolver
    {
        private readonly SocketError _error;
        private readonly int _failures;

        public FailingResolver(SocketError error, int failures)
            : base("game.example", RetryDelays)
        {
            this._error = error;
            this._failures = failures;
        }

        public static TimeSpan[] RetryDelays { get; } = [TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero];

        public int Attempts { get; private set; }

        protected override ValueTask<IPHostEntry> GetHostEntryAsync(string hostName)
        {
            this.Attempts++;
            if (this.Attempts <= this._failures)
            {
                throw new SocketException((int)this._error);
            }

            return ValueTask.FromResult(new IPHostEntry { HostName = hostName, AddressList = [IPAddress.Loopback, ResolvedAddress] });
        }
    }
}
