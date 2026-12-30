namespace OldMu.Site;

using System.Text.Json;
using System.Text.Json.Nodes;

/// <content>The Global Market.</content>
public sealed partial class GameServerApi
{
    /// <summary>Gets the items on sale.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The settings, which are missing while the market is closed, and the listings; or <c>null</c> when the server isn't reachable.</returns>
    public async Task<JsonNode?> GetMarketAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var request = this.CreateRequest(HttpMethod.Get, "api/market");
            using var response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            }

            this._logger.LogError("Reading the market failed with {Status}.", (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            this._logger.LogError(ex, "The game server API is not reachable.");
        }

        return null;
    }

    /// <summary>Gets what a signed in player has on the market, and the items of the character which is in the game.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result, and the listings and items.</returns>
    public Task<(OwnAccountResult Result, JsonNode? Market)> GetOwnMarketAsync(string loginName, string stamp, CancellationToken cancellationToken)
        => this.PostOwnAccountAsync(loginName, "/market", new { stamp }, cancellationToken);

    /// <summary>Puts an item of a signed in player, or some pieces of a stack, on the market.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="itemId">The identifier of the item.</param>
    /// <param name="itemVersion">The version of the item which the player saw.</param>
    /// <param name="price">The amounts by the keys of the currencies, for all pieces together.</param>
    /// <param name="pieces">The number of pieces of a stack; or <c>null</c>, to sell the whole item.</param>
    /// <returns>The result, and the status.</returns>
    public Task<(OwnAccountResult Result, string? Status)> SellOnMarketAsync(string loginName, string stamp, Guid itemId, string itemVersion, IReadOnlyDictionary<string, int> price, int? pieces)
        => this.ActOnMarketAsync(loginName, "/market/sell", new { stamp, itemId, itemVersion, price, pieces });

    /// <summary>Buys an item for a signed in player.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="listingId">The identifier of the listing.</param>
    /// <returns>The result, and the status.</returns>
    public Task<(OwnAccountResult Result, string? Status)> BuyOnMarketAsync(string loginName, string stamp, Guid listingId)
        => this.ActOnMarketAsync(loginName, "/market/buy", new { stamp, listingId });

    /// <summary>Takes the item or the payment of an own listing back.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="listingId">The identifier of the listing.</param>
    /// <returns>The result, and the status.</returns>
    public Task<(OwnAccountResult Result, string? Status)> TakeFromMarketAsync(string loginName, string stamp, Guid listingId)
        => this.ActOnMarketAsync(loginName, "/market/take", new { stamp, listingId });

    private async Task<(OwnAccountResult Result, string? Status)> ActOnMarketAsync(string loginName, string path, object body)
    {
        var (result, node) = await this.PostOwnAccountAsync(loginName, path, body, CancellationToken.None).ConfigureAwait(false);
        return (result, (string?)node?["status"]);
    }
}
