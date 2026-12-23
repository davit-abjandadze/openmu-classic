namespace OldMu.Site;

using System.Net;
using System.Text.RegularExpressions;

/// <summary>Tells whether the Twitch channel of the site is live.</summary>
/// <remarks>
/// The API of Twitch needs a registered application with a secret. The preview picture of a channel
/// doesn't: while the channel is live it's there, otherwise Twitch redirects to a placeholder.
/// </remarks>
public sealed partial class TwitchStream(IHttpClientFactory clients, ILogger<TwitchStream> logger)
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim _gate = new(1);
    private string _channel = string.Empty;
    private bool _live;
    private DateTimeOffset _refreshAt;

    /// <summary>Gets the name of a channel out of what the admin typed: the name itself or the address of the channel.</summary>
    /// <param name="input">The name or the address.</param>
    /// <returns>The name in lower case; empty, if nothing was typed; <see langword="null"/>, if it isn't a channel.</returns>
    public static string? ParseChannel(string? input)
    {
        var text = input?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            return string.Empty;
        }

        var match = ChannelPattern().Match(text);
        return match.Success ? match.Groups["name"].Value.ToLowerInvariant() : null;
    }

    /// <summary>Checks whether the channel is live; all visitors share the answer for a minute.</summary>
    /// <param name="channel">The name of the channel.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/>, if the channel is live.</returns>
    public async Task<bool> IsLiveAsync(string channel, CancellationToken cancellationToken)
    {
        if (channel.Length == 0)
        {
            return false;
        }

        await this._gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (channel != this._channel || DateTimeOffset.UtcNow >= this._refreshAt)
            {
                this._live = await this.RequestAsync(channel).ConfigureAwait(false);
                this._channel = channel;
                this._refreshAt = DateTimeOffset.UtcNow + CacheDuration;
            }

            return this._live;
        }
        finally
        {
            this._gate.Release();
        }
    }

    [GeneratedRegex(@"^(?:(?:https?://)?(?:(?:www|m)\.)?twitch\.tv/|@)?(?<name>[a-z0-9]\w{1,24})/?(?:\?.*)?$", RegexOptions.IgnoreCase | RegexOptions.ECMAScript)]
    private static partial Regex ChannelPattern();

    // Not cancelled with the visitor who happened to ask first: the others wait for the same answer.
    private async Task<bool> RequestAsync(string channel)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, $"https://static-cdn.jtvnw.net/previews-ttv/live_user_{channel}-640x360.jpg");
            using var response = await clients.CreateClient(nameof(TwitchStream)).SendAsync(request).ConfigureAwait(false);
            if (response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.Found))
            {
                logger.LogWarning("Twitch answered {Status} for the channel {Channel}; the stream stays hidden.", (int)response.StatusCode, channel);
            }

            return response.StatusCode == HttpStatusCode.OK;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning("Could not ask Twitch for the channel {Channel}; the stream stays hidden: {Error}", channel, ex.Message);
            return false;
        }
    }
}
