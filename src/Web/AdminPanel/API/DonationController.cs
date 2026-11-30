// <copyright file="DonationController.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.Text.Json.Nodes;
using System.Threading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Auth;
using MUnique.OpenMU.Web.AdminPanel.Operations;

/// <summary>
/// Rewards the donations which a donation website has received, e.g. with the VIP status.
/// </summary>
/// <remarks>
/// It needs the cash shop role, the role of payment integrations. The website decides when a donation
/// is paid and keeps track of which donations it already rewarded; this server only applies the reward.
/// </remarks>
/// <param name="operations">The shared, audited account operations.</param>
[ApiController]
[Route("api/donations")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedCashShop)]
public sealed class DonationController(AccountWriteOperations operations) : ControllerBase
{
    /// <summary>Gives the account of a character the VIP status for some days, or extends it.</summary>
    /// <param name="request">The character, the days and the order of the donation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The login name and the end of the VIP status; <c>400</c> if the character doesn't exist,
    /// <c>409</c> if its account is online (the reward can be sent again later).
    /// </returns>
    [HttpPost("vip")]
    public ValueTask<JsonObject> GrantVipAsync([FromBody] DonationVipRequest request, CancellationToken cancellationToken)
        => operations.GrantDonationVipAsync(request.CharacterName ?? string.Empty, request.Days, request.Reference ?? string.Empty, cancellationToken);
}

/// <summary>A VIP reward of a donation.</summary>
/// <param name="CharacterName">The exact name of a character of the account.</param>
/// <param name="Days">The number of VIP days.</param>
/// <param name="Reference">The order of the donation.</param>
public sealed record DonationVipRequest(string? CharacterName, int Days, string? Reference);
