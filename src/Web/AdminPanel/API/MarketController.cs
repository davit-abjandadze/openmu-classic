// <copyright file="MarketController.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.Text.Json.Nodes;
using System.Threading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MUnique.OpenMU.Web.AdminPanel.Auth;
using MUnique.OpenMU.Web.AdminPanel.Operations;

/// <summary>
/// The global market for the website.
/// </summary>
/// <param name="operations">The market operations.</param>
/// <remarks>
/// The answers to the actions have the status code <c>200</c>, also when the game refused them, e.g. because someone
/// else bought the item before; the <c>status</c> tells it. It's <c>400</c> when the stamp isn't valid (anymore).
/// </remarks>
[ApiController]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedRegistration)]
public sealed class MarketController(MarketOperations operations) : ControllerBase
{
    /// <summary>Reads the items on sale.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>200</c> with the settings and the listings.</returns>
    [HttpGet("api/market")]
    public ValueTask<JsonObject> ListAsync(CancellationToken cancellationToken)
        => operations.ListAsync(cancellationToken);

    /// <summary>Reads what a signed in player has on the market and can sell.</summary>
    /// <param name="loginName">The exact account login name.</param>
    /// <param name="session">The stamp of the sign-in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>200</c> with the own listings and the items of the inventory.</returns>
    [HttpPost("api/accounts/{loginName}/own/market")]
    public ValueTask<JsonObject> GetOwnAsync(string loginName, [FromBody] OwnAccountSession session, CancellationToken cancellationToken)
        => operations.GetOwnAsync(loginName, session.Stamp, cancellationToken);

    /// <summary>Puts an item, or some pieces of a stack, on the market.</summary>
    /// <param name="loginName">The exact account login name.</param>
    /// <param name="sale">The stamp of the sign-in, the item and the price.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>200</c> with the status.</returns>
    [HttpPost("api/accounts/{loginName}/own/market/sell")]
    public ValueTask<JsonObject> SellAsync(string loginName, [FromBody] MarketSellRequest sale, CancellationToken cancellationToken)
        => operations.SellAsync(loginName, sale.Stamp, sale.ItemId, sale.ItemVersion, sale.Price, sale.Pieces, cancellationToken);

    /// <summary>Buys an item.</summary>
    /// <param name="loginName">The exact account login name.</param>
    /// <param name="listing">The stamp of the sign-in and the listing.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>200</c> with the status.</returns>
    [HttpPost("api/accounts/{loginName}/own/market/buy")]
    public ValueTask<JsonObject> BuyAsync(string loginName, [FromBody] MarketListingRequest listing, CancellationToken cancellationToken)
        => operations.BuyAsync(loginName, listing.Stamp, listing.ListingId, cancellationToken);

    /// <summary>Takes the item or the payment of an own listing back.</summary>
    /// <param name="loginName">The exact account login name.</param>
    /// <param name="listing">The stamp of the sign-in and the listing.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>200</c> with the status.</returns>
    [HttpPost("api/accounts/{loginName}/own/market/take")]
    public ValueTask<JsonObject> TakeAsync(string loginName, [FromBody] MarketListingRequest listing, CancellationToken cancellationToken)
        => operations.TakeAsync(loginName, listing.Stamp, listing.ListingId, cancellationToken);
}
