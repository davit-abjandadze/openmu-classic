// <copyright file="MarketOperations.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations;

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.GlobalMarket;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;

/// <summary>The global market on the website: everyone sees the items on sale, and signed in players sell and buy.</summary>
/// <param name="persistence">The persistence provider.</param>
/// <param name="configurations">The shared configuration source.</param>
/// <param name="servers">The server registry.</param>
/// <param name="login">The login server.</param>
/// <param name="executor">The authorization and audit service.</param>
/// <remarks>
/// It needs only the <see cref="AdminRoles.Registration"/> role and the stamp of a signed in player, like the
/// <see cref="OwnAccountOperations"/>. The items themselves are moved by the game server on which the player is.
/// </remarks>
public sealed class MarketOperations(IPersistenceContextProvider persistence, IDataSource<GameConfiguration> configurations, IServerProvider servers, ILoginServer login, AdminOperationExecutor executor)
{
    /// <summary>
    /// The maximum number of listings which are shown. It's far more than all players can have with the usual limit
    /// per account; it only protects the server.
    /// </summary>
    internal const int MaximumShownListings = 5000;

    private const string NotExposedReason = "Players trade their own items on the website with their password.";

    /// <summary>Reads the items on sale.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The settings, or <c>null</c> when the market is closed, and the listings, the newest ones first.</returns>
    [AdminOperation("Registration")]
    [NotExposedToAgents("The list of all items is far longer than what an agent may read at once.")]
    public async ValueTask<JsonObject> ListAsync(CancellationToken cancellationToken)
    {
        await executor.RequireAsync(AdminRoles.Registration, cancellationToken).ConfigureAwait(false);
        using var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false);
        var listings = await context.GetMarketListingsOnSaleAsync(MaximumShownListings, cancellationToken).ConfigureAwait(false);
        var settings = this.GetSettings();

        // The items which weren't sold in time only wait for their sellers.
        return AdminReadResult.From(new
        {
            settings,
            listings = listings.Where(listing => !(GetExpiry(listing, settings) <= DateTime.UtcNow)).Select(listing => ToView(listing, settings)),
        });
    }

    /// <summary>Reads what a signed in player has on the market and can sell.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="stamp">The stamp of <see cref="OwnAccountOperations.SignInAsync"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The own listings, and the character with the items of its inventory, or <c>null</c> when the account isn't in the game.</returns>
    [AdminOperation("Registration")]
    [NotExposedToAgents(NotExposedReason)]
    public async ValueTask<JsonObject> GetOwnAsync(string loginName, string stamp, CancellationToken cancellationToken)
    {
        await executor.RequireAsync(AdminRoles.Registration, cancellationToken).ConfigureAwait(false);
        using var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false);
        var account = await OwnAccountOperations.GetSignedInAsync(context, loginName, stamp, cancellationToken).ConfigureAwait(false);
        var listings = await context.GetMarketListingsOfAccountsAsync([account.GetId()], null, cancellationToken).ConfigureAwait(false);
        var trader = await this.FindMarketAsync(account.LoginName).ConfigureAwait(false) is { } market
            ? await market.GetTraderAsync(account.LoginName).ConfigureAwait(false)
            : null;
        var settings = this.GetSettings();
        return AdminReadResult.From(new
        {
            loginName = account.LoginName,
            listings = listings.Select(listing => ToView(listing, settings)),
            trader = trader is null
                ? null
                : new
                {
                    character = trader.CharacterName,
                    busy = trader.IsBusy,
                    items = trader.Items.Select(item => new { id = item.Id, version = item.Version, item = JsonNode.Parse(item.Description) }),
                },
        });
    }

    /// <summary>Puts an item of a signed in player, or some pieces of a stack, on the market.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="stamp">The stamp of <see cref="OwnAccountOperations.SignInAsync"/>.</param>
    /// <param name="itemId">The identifier of the item.</param>
    /// <param name="itemVersion">The version of the item which was shown to the player.</param>
    /// <param name="price">The amounts by the keys of the currencies, for all pieces together.</param>
    /// <param name="pieces">The number of pieces of a stack which are sold; or <c>null</c>, to sell the whole item.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The status, see <see cref="MarketActionResult"/>.</returns>
    [AdminOperation("Registration", ReadOnly = false)]
    [NotExposedToAgents(NotExposedReason)]
    public ValueTask<JsonObject> SellAsync(string loginName, string stamp, Guid itemId, string itemVersion, IReadOnlyDictionary<string, int> price, int? pieces, CancellationToken cancellationToken)
        => this.ExecuteAsync("market_sell", new { loginName, itemId, price, pieces }, loginName, stamp, (market, name) => market.SellAsync(name, itemId, itemVersion, price, pieces), cancellationToken);

    /// <summary>Buys an item for a signed in player.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="stamp">The stamp of <see cref="OwnAccountOperations.SignInAsync"/>.</param>
    /// <param name="listingId">The identifier of the listing.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The status, see <see cref="MarketActionResult"/>.</returns>
    [AdminOperation("Registration", ReadOnly = false)]
    [NotExposedToAgents(NotExposedReason)]
    public ValueTask<JsonObject> BuyAsync(string loginName, string stamp, Guid listingId, CancellationToken cancellationToken)
        => this.ExecuteAsync("market_buy", new { loginName, listingId }, loginName, stamp, (market, name) => market.BuyAsync(name, listingId), cancellationToken);

    /// <summary>Takes the item or the payment of an own listing back into the inventory of a signed in player.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="stamp">The stamp of <see cref="OwnAccountOperations.SignInAsync"/>.</param>
    /// <param name="listingId">The identifier of the listing.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The status, see <see cref="MarketActionResult"/>.</returns>
    [AdminOperation("Registration", ReadOnly = false)]
    [NotExposedToAgents(NotExposedReason)]
    public ValueTask<JsonObject> TakeAsync(string loginName, string stamp, Guid listingId, CancellationToken cancellationToken)
        => this.ExecuteAsync("market_take", new { loginName, listingId }, loginName, stamp, (market, name) => market.TakeAsync(name, listingId), cancellationToken);

    private static DateTime? GetExpiry(MarketListing listing, MarketSettings? settings)
        => settings?.ListingHours is { } hours ? listing.CreatedAt.ToUniversalTime().AddHours(hours) : null;

    /// <summary>The account of the seller is left out, because a login name is half of the way into an account.</summary>
    private static object ToView(MarketListing listing, MarketSettings? settings) => new
    {
        id = listing.GetId(),
        seller = listing.SellerName,
        price = MarketPrice.TryParse(listing.Price)?.Parts.ToDictionary(part => part.Currency.Key, part => part.Amount),
        item = JsonNode.Parse(listing.ItemDescription),
        createdUtc = listing.CreatedAt.ToUniversalTime(),
        expiresUtc = GetExpiry(listing, settings),
        sold = listing.State == MarketListingState.Sold,
        buyer = listing.BuyerName,
    };

    private MarketSettings? GetSettings()
        => servers.Servers.OfType<IGlobalMarket>().Select(market => market.Settings).FirstOrDefault(settings => settings is not null);

    private ValueTask<JsonObject> ExecuteAsync(string operationName, object arguments, string loginName, string stamp, Func<IGlobalMarket, string, ValueTask<MarketActionResult>> action, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Registration,
            operationName,
            arguments,
            async _ =>
            {
                Account account;
                using (var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false))
                {
                    account = await OwnAccountOperations.GetSignedInAsync(context, loginName, stamp, cancellationToken).ConfigureAwait(false);
                }

                // Banned players can still sign in on the website, but they aren't in the game.
                var result = await this.FindMarketAsync(account.LoginName).ConfigureAwait(false) is { } market
                    ? await action(market, account.LoginName).ConfigureAwait(false)
                    : MarketActionResult.NotInGame;
                return AdminReadResult.From(new { loginName = account.LoginName, status = JsonNamingPolicy.CamelCase.ConvertName(result.ToString()) });
            },
            cancellationToken);

    private async ValueTask<IGlobalMarket?> FindMarketAsync(string loginName)
        => await PlayerWriteOperations.FindServerAsync(servers, login, loginName).ConfigureAwait(false) as IGlobalMarket;

    private async ValueTask<IPlayerContext> CreateContextAsync(CancellationToken cancellationToken)
        => persistence.CreateNewPlayerContext(await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false));
}
