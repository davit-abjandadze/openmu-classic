namespace OldMu.Site;

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Net.Http.Headers;

/// <summary>
/// The list of the items on the Global Market, which all visitors share for a few seconds, so that a full page doesn't
/// ask the game server for each of them.
/// </summary>
/// <param name="logger">The logger.</param>
public sealed class MarketBoard(ILogger<MarketBoard> logger)
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim _gate = new(1);
    private byte[]? _json;
    private EntityTagHeaderValue? _tag;
    private DateTime _refreshAt;

    /// <summary>Reads the list.</summary>
    /// <param name="api">The connection to the game server.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The JSON for the page with its tag, or <c>null</c> when the game server isn't reachable.</returns>
    public async Task<(byte[] Json, EntityTagHeaderValue Tag)?> ReadAsync(GameServerApi api, CancellationToken cancellationToken)
    {
        await this._gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (DateTime.UtcNow >= this._refreshAt)
            {
                this._json = await api.GetMarketAsync(cancellationToken).ConfigureAwait(false) is { } market ? this.ToJson(market) : null;
                this._tag = this._json is null ? null : new EntityTagHeaderValue($"\"{Convert.ToHexString(SHA256.HashData(this._json).AsSpan(0, 12))}\"");
                this._refreshAt = DateTime.UtcNow + CacheDuration;
            }

            return this._json is null ? null : (this._json, this._tag!);
        }
        finally
        {
            this._gate.Release();
        }
    }

    /// <summary>Forgets the list, because a player just changed it.</summary>
    public void Forget() => this._refreshAt = DateTime.MinValue;

    /// <summary>Copies what the page shows and nothing else.</summary>
    private byte[]? ToJson(JsonNode market)
    {
        try
        {
            return JsonSerializer.SerializeToUtf8Bytes(
                new
                {
                    settings = market["settings"],
                    listings = (market["listings"] as JsonArray ?? []).OfType<JsonObject>().Select(listing => new
                    {
                        id = listing["id"],
                        seller = listing["seller"],
                        price = listing["price"],
                        item = listing["item"],
                    }),
                },
                JsonSerializerOptions.Web);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException)
        {
            logger.LogError(ex, "The list of the market couldn't be read.");
            return null;
        }
    }
}
