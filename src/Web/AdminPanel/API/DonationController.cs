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

    /// <summary>Gives the account of a character the Legend status for some days, or extends it, optionally together with VIP days.</summary>
    /// <param name="request">The character, the days and the order of the donation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The login name and the ends of the statuses; <c>400</c> if the character doesn't exist,
    /// <c>409</c> if its account is online (the reward can be sent again later).
    /// </returns>
    [HttpPost("legend")]
    public ValueTask<JsonObject> GrantLegendAsync([FromBody] DonationLegendRequest request, CancellationToken cancellationToken)
        => operations.GrantDonationLegendAsync(request.CharacterName ?? string.Empty, request.Days, request.VipDays, request.Reference ?? string.Empty, cancellationToken);

    /// <summary>Gives the account of a character the buff against monsters for some days, or extends it, optionally together with VIP days.</summary>
    /// <param name="request">The character, the days and the order of the donation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The login name and the ends of the statuses; <c>400</c> if the character doesn't exist,
    /// <c>409</c> if its account is online (the reward can be sent again later).
    /// </returns>
    [HttpPost("pve-buff")]
    public ValueTask<JsonObject> GrantPveBuffAsync([FromBody] DonationPveBuffRequest request, CancellationToken cancellationToken)
        => operations.GrantDonationPveBuffAsync(request.CharacterName ?? string.Empty, request.Days, request.VipDays, request.Reference ?? string.Empty, cancellationToken);

    /// <summary>Unlocks inventory extensions of a character, as if it used that many Magic Backpacks.</summary>
    /// <param name="request">The character, the number of extensions and the order of the donation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The login name and the number of extensions of the character; <c>400</c> if the character doesn't exist
    /// or can't take that many, <c>409</c> if its account is online (the reward can be sent again later).
    /// </returns>
    [HttpPost("inventory-extensions")]
    public ValueTask<JsonObject> GrantInventoryExtensionsAsync([FromBody] DonationInventoryExtensionRequest request, CancellationToken cancellationToken)
        => operations.GrantDonationInventoryExtensionsAsync(request.CharacterName ?? string.Empty, request.Count, request.Reference ?? string.Empty, cancellationToken);

    /// <summary>Extends the vault of an account, as if it used a Vault Expansion Certificate.</summary>
    /// <param name="request">The account and the order of the donation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The login name; <c>400</c> if the account doesn't exist or its vault is already extended,
    /// <c>409</c> if it's online (the reward can be sent again later).
    /// </returns>
    [HttpPost("vault-expansion")]
    public ValueTask<JsonObject> GrantVaultExpansionAsync([FromBody] DonationVaultExpansionRequest request, CancellationToken cancellationToken)
        => operations.GrantDonationVaultExpansionAsync(request.LoginName ?? string.Empty, request.Reference ?? string.Empty, cancellationToken);

    /// <summary>Unlocks the return to the hunting grounds (the buttons of the Telegram bot) for an account, forever.</summary>
    /// <param name="request">The account and the order of the donation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The login name; <c>400</c> if the account doesn't exist or has it already,
    /// <c>409</c> if it's online (the reward can be sent again later).
    /// </returns>
    [HttpPost("farm-return")]
    public ValueTask<JsonObject> GrantFarmReturnAsync([FromBody] DonationFarmReturnRequest request, CancellationToken cancellationToken)
        => operations.GrantDonationFarmReturnAsync(request.LoginName ?? string.Empty, request.Reference ?? string.Empty, cancellationToken);

    /// <summary>Gives a character another name.</summary>
    /// <param name="request">The character, its new name and the order of the donation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The login name and the new name; <c>400</c> if the account has no such character or the name isn't allowed or
    /// is already taken, <c>409</c> if its account is online (the reward can be sent again later).
    /// </returns>
    [HttpPost("rename")]
    public ValueTask<JsonObject> RenameAsync([FromBody] DonationRenameRequest request, CancellationToken cancellationToken)
        => operations.RenameDonationCharacterAsync(request.LoginName ?? string.Empty, request.CharacterName ?? string.Empty, request.NewName ?? string.Empty, request.Reference ?? string.Empty, cancellationToken);

    /// <summary>Turns a character into another class.</summary>
    /// <param name="request">The character, its new class and the order of the donation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The login name, the character and the class which it has now; <c>400</c> if the account has no such character, can't choose
    /// the class or the character wears something which the class can't wear, <c>409</c> if its account is online (the reward can be sent again later).
    /// </returns>
    [HttpPost("class")]
    public ValueTask<JsonObject> ChangeClassAsync([FromBody] DonationClassChangeRequest request, CancellationToken cancellationToken)
        => operations.ChangeDonationCharacterClassAsync(request.LoginName ?? string.Empty, request.CharacterName ?? string.Empty, request.ClassNumber, request.Reference ?? string.Empty, cancellationToken);
}
