// <copyright file="OwnAccountController.cs" company="MUnique">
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
/// The account page of the website: players see their own account, after they gave its password.
/// </summary>
/// <param name="operations">The account operations.</param>
[ApiController]
[Route("api/accounts/{loginName}/own")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.ApiSchemes, Policy = AdminPolicies.AuthenticatedRegistration)]
public sealed class OwnAccountController(OwnAccountOperations operations) : ControllerBase
{
    /// <summary>Checks the password of an account.</summary>
    /// <param name="loginName">The exact account login name.</param>
    /// <param name="credentials">The password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// <c>200</c> with the stamp for <see cref="GetAsync"/>, <c>400</c> when the login or the password is wrong,
    /// and <c>403</c> for a privileged account.
    /// </returns>
    [HttpPost("session")]
    public ValueTask<JsonObject> SignInAsync(string loginName, [FromBody] OwnAccountPassword credentials, CancellationToken cancellationToken)
        => operations.SignInAsync(loginName, credentials.Password, cancellationToken);

    /// <summary>Reads the account of a signed in player.</summary>
    /// <param name="loginName">The exact account login name.</param>
    /// <param name="session">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>200</c> with the account, or <c>400</c> when the stamp isn't valid (anymore).</returns>
    [HttpPost]
    public ValueTask<JsonObject> GetAsync(string loginName, [FromBody] OwnAccountSession session, CancellationToken cancellationToken)
        => operations.GetAsync(loginName, session.Stamp, cancellationToken);

    /// <summary>Logs the account of a signed in player out of the game.</summary>
    /// <param name="loginName">The exact account login name.</param>
    /// <param name="session">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>200</c> with whether the account was in the game, or <c>400</c> when the stamp isn't valid (anymore).</returns>
    [HttpPost("game-logout")]
    public ValueTask<JsonObject> LogOutOfGameAsync(string loginName, [FromBody] OwnAccountSession session, CancellationToken cancellationToken)
        => operations.LogOutOfGameAsync(loginName, session.Stamp, cancellationToken);

    /// <summary>Moves a character of a signed in player to the town Lorencia.</summary>
    /// <param name="loginName">The exact account login name.</param>
    /// <param name="character">The stamp of <see cref="SignInAsync"/> and the name of the character.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// <c>200</c> with the status <c>moved</c>, <c>moved_offline</c>, <c>busy</c> or <c>other_character</c>, <c>400</c> when the
    /// stamp isn't valid (anymore), and <c>409</c> when the account can't be changed right now.
    /// </returns>
    [HttpPost("character-to-town")]
    public ValueTask<JsonObject> MoveCharacterToTownAsync(string loginName, [FromBody] OwnAccountCharacter character, CancellationToken cancellationToken)
        => operations.MoveCharacterToTownAsync(loginName, character.Stamp, character.Character, cancellationToken);

    /// <summary>Creates the one-time code with which the owner links a Discord user to the account.</summary>
    /// <param name="loginName">The exact account login name.</param>
    /// <param name="credentials">The password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>200</c> with the code, <c>400</c> when the password is wrong, and <c>403</c> for a privileged account.</returns>
    [HttpPost("discord-code")]
    public ValueTask<JsonObject> CreateDiscordCodeAsync(string loginName, [FromBody] OwnAccountPassword credentials, CancellationToken cancellationToken)
        => operations.CreateDiscordCodeAsync(loginName, credentials.Password, cancellationToken);

    /// <summary>Creates the link to the Telegram bot which sends messages about the characters of the account.</summary>
    /// <param name="loginName">The exact account login name.</param>
    /// <param name="request">The stamp of <see cref="SignInAsync"/> and the language of the messages.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>200</c> with the link, <c>400</c> when the stamp isn't valid (anymore), and <c>503</c> without a bot.</returns>
    [HttpPost("telegram-link")]
    public ValueTask<JsonObject> CreateTelegramLinkAsync(string loginName, [FromBody] OwnAccountTelegramLink request, CancellationToken cancellationToken)
        => operations.CreateTelegramLinkAsync(loginName, request.Stamp, request.Language, cancellationToken);

    /// <summary>Ends the messages in Telegram about the characters of the account.</summary>
    /// <param name="loginName">The exact account login name.</param>
    /// <param name="session">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>200</c>, or <c>400</c> when the stamp isn't valid (anymore).</returns>
    [HttpPost("telegram-unlink")]
    public ValueTask<JsonObject> UnlinkTelegramAsync(string loginName, [FromBody] OwnAccountSession session, CancellationToken cancellationToken)
        => operations.UnlinkTelegramAsync(loginName, session.Stamp, cancellationToken);

    /// <summary>Turns the messages about the characters of the account on or off.</summary>
    /// <param name="loginName">The exact account login name.</param>
    /// <param name="notification">The stamp of <see cref="SignInAsync"/> and the messages.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>200</c> with what is on now, <c>400</c> when the stamp isn't valid (anymore), and <c>409</c> when the account isn't linked.</returns>
    [HttpPost("notifications")]
    public ValueTask<JsonObject> SetNotificationAsync(string loginName, [FromBody] OwnAccountNotification notification, CancellationToken cancellationToken)
        => operations.SetNotificationAsync(loginName, notification.Stamp, notification.Service, notification.Type, notification.Enabled, cancellationToken);
}
