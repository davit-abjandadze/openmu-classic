// <copyright file="AccountMailController.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.API;

using System.Text.Json.Nodes;
using System.Threading;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MUnique.OpenMU.Web.AdminPanel.Auth;
using MUnique.OpenMU.Web.AdminPanel.Operations.AccountMail;

/// <summary>
/// The letters to players, for the website: they confirm the e-mail address, and set a new password with it.
/// </summary>
/// <param name="operations">The operations.</param>
/// <remarks>All of them answer <c>503</c> while the server has no settings for sending letters.</remarks>
[ApiController]
[Route("api/accounts")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedRegistration)]
public sealed class AccountMailController(AccountMailOperations operations) : ControllerBase
{
    /// <summary>Sends a letter with which the owner of an account confirms an e-mail address for it.</summary>
    /// <param name="loginName">The exact account login name.</param>
    /// <param name="request">The password, the address and the language.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// <c>200</c> when it's sent or already confirmed, <c>400</c> when the password is wrong or the address is invalid,
    /// <c>403</c> for a privileged account, and <c>409</c> when too many letters were sent.
    /// </returns>
    [HttpPost("{loginName}/own/email")]
    public ValueTask<JsonObject> SendConfirmationAsync(string loginName, [FromBody] AccountMailConfirmationRequest request, CancellationToken cancellationToken)
        => operations.SendConfirmationAsync(loginName, request.Password, request.EMail, request.Language, cancellationToken);

    /// <summary>Confirms an e-mail address with the link in the letter.</summary>
    /// <param name="link">The token of the link.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>200</c> with the login name, or <c>400</c> when the link isn't valid (anymore).</returns>
    [HttpPost("email-confirmation")]
    public ValueTask<JsonObject> ConfirmAsync([FromBody] AccountMailToken link, CancellationToken cancellationToken)
        => operations.ConfirmAsync(link.Token, cancellationToken);

    /// <summary>Sends a letter with the link for a new password, if there is such an account with a confirmed address.</summary>
    /// <param name="request">The login name or the address, and the language.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>200</c>, no matter if a letter was sent.</returns>
    [HttpPost("recovery")]
    public ValueTask<JsonObject> RequestRecoveryAsync([FromBody] AccountRecoveryRequest request, CancellationToken cancellationToken)
        => operations.RequestRecoveryAsync(request.Account, request.Language, cancellationToken);

    /// <summary>Sets a new password with the link in the letter.</summary>
    /// <param name="recovery">The token of the link and the new password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// <c>200</c> with the login name, <c>400</c> when the link isn't valid (anymore) or the password is invalid,
    /// and <c>409</c> when the account is online.
    /// </returns>
    [HttpPost("recovery/password")]
    public ValueTask<JsonObject> RecoverPasswordAsync([FromBody] AccountRecovery recovery, CancellationToken cancellationToken)
        => operations.RecoverPasswordAsync(recovery.Token, recovery.NewPassword, cancellationToken);
}
