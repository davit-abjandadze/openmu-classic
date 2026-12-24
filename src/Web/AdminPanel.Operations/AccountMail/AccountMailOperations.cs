// <copyright file="AccountMailOperations.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.AccountMail;

using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using Microsoft.AspNetCore.DataProtection;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.AccountLinking;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;

/// <summary>Confirms the e-mail addresses of players, and lets them set a new password with a letter to the confirmed address.</summary>
/// <param name="persistence">The persistence provider.</param>
/// <param name="configurations">The shared configuration source.</param>
/// <param name="login">The login server.</param>
/// <param name="dataProtection">Protects the tokens of the links.</param>
/// <param name="settings">The settings of the letters.</param>
/// <param name="letters">The letters which wait to be sent.</param>
/// <param name="time">The clock.</param>
/// <param name="executor">The authorization and audit service.</param>
/// <remarks>
/// It needs only the <see cref="AdminRoles.Registration"/> role, like the registration itself. This server sends the letters
/// and never gives the tokens to the website, so the API key of the website isn't enough to take an account over.
/// Only a confirmed address gets a link for a new password: with a mistyped one, it would go to a stranger.
/// The tokens aren't stored. They contain the stamp of the password, so a new password makes all earlier links worthless,
/// including the used one.
/// </remarks>
public sealed class AccountMailOperations(
    IPersistenceContextProvider persistence,
    IDataSource<GameConfiguration> configurations,
    ILoginServer login,
    IDataProtectionProvider dataProtection,
    AccountMailSettings settings,
    AccountMailQueue letters,
    TimeProvider time,
    AdminOperationExecutor executor)
{
    /// <summary>The longest address which is accepted.</summary>
    public const int MaximumAddressLength = 100;

    /// <summary>The accounts with the same address, for which one letter has links.</summary>
    private const int MaximumAccountsPerLetter = 10;

    private const string NotExposedReason = "Players confirm their address and recover their password on the website. Agents reset a password with accounts_reset_password.";
    private const string InvalidLink = "The link isn't valid anymore.";

    /// <summary>Gets the time in which an address has to be confirmed.</summary>
    public static TimeSpan ConfirmationValidity { get; } = TimeSpan.FromDays(3);

    /// <summary>Gets the time in which the link for a new password has to be used.</summary>
    public static TimeSpan RecoveryValidity { get; } = TimeSpan.FromHours(1);

    /// <summary>Gets whether the address of an account is confirmed.</summary>
    /// <param name="account">The account.</param>
    /// <param name="link">The link of the account for <see cref="AccountLinkService.EMailProvider"/>.</param>
    /// <returns><c>true</c>, if it's confirmed.</returns>
    public static bool IsConfirmed(Account account, AccountExternalLink? link)
        => link?.ExternalUserId is not null && account.EMail.Length > 0 && IsSameAddress(link.ExternalUserName, account.EMail);

    /// <summary>Sends a letter with which the owner of an account confirms an e-mail address for it.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="password">The password; never recorded.</param>
    /// <param name="eMail">The address. The account keeps its current one until this one is confirmed.</param>
    /// <param name="language">The language of the letter: <c>en</c>, <c>ru</c> or <c>ka</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The status <c>sent</c>, or <c>confirmed</c> when it's confirmed already.</returns>
    /// <remarks>
    /// It needs the password and not just the stamp of a session: the confirmed address can set a new password, so an
    /// open session on a shared computer must not be enough to take the account over.
    /// </remarks>
    [AdminOperation("Registration", ReadOnly = false)]
    [NotExposedToAgents(NotExposedReason)]
    public ValueTask<JsonObject> SendConfirmationAsync(string loginName, string password, string eMail, string? language, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Registration,
            "accounts_send_email_confirmation",
            new { loginName },
            async _ =>
            {
                this.RequireConfigured();
                if (!IsValidAddress(eMail))
                {
                    throw new AdminOperationException("The e-mail address is invalid.", AdminOperationErrorKind.InvalidInput);
                }

                using var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false);
                var account = await OwnAccountOperations.AuthenticateAsync(context, loginName, password, cancellationToken).ConfigureAwait(false);
                if (IsSameAddress(eMail, account.EMail) && await IsConfirmedAsync(context, account, cancellationToken).ConfigureAwait(false))
                {
                    return AdminReadResult.From(new { loginName = account.LoginName, status = "confirmed" });
                }

                var token = this.CreateProtector("Confirm").Protect(
                    JsonSerializer.Serialize(new LinkContent(account.LoginName, eMail, OwnAccountOperations.CreateStamp(account), account.EMail)),
                    ConfirmationValidity);
                if (!letters.TryAdd(new AccountLetterWriter(settings).WriteConfirmation(eMail, language, account.LoginName, token)))
                {
                    throw new AdminOperationException("Too many letters were sent. Try again later.", AdminOperationErrorKind.Conflict);
                }

                return AdminReadResult.From(new { loginName = account.LoginName, status = "sent" });
            },
            cancellationToken);

    /// <summary>Confirms the address to which a letter of <see cref="SendConfirmationAsync"/> was sent.</summary>
    /// <param name="token">The token of the link; never recorded.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login name of the account.</returns>
    [AdminOperation("Registration", ReadOnly = false)]
    [NotExposedToAgents(NotExposedReason)]
    public async ValueTask<JsonObject> ConfirmAsync(string token, CancellationToken cancellationToken)
    {
        await executor.RequireAsync(AdminRoles.Registration, cancellationToken).ConfigureAwait(false);
        var content = this.ReadToken("Confirm", token);
        return await executor.ExecuteAsync(
            AdminRoles.Registration,
            "accounts_confirm_email",
            new { loginName = content.LoginName },
            async _ =>
            {
                using var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false);
                var account = await GetAccountAsync(context, content, cancellationToken).ConfigureAwait(false);

                // After another address was confirmed, an older link must not bring the earlier one back.
                if (!IsSameAddress(account.EMail, content.EMail) && !IsSameAddress(account.EMail, content.CurrentEMail))
                {
                    throw new AdminOperationException(InvalidLink, AdminOperationErrorKind.InvalidInput);
                }

                var accountId = account.GetId();
                await context.TryReplaceEMailAsync(accountId, content.EMail, cancellationToken).ConfigureAwait(false);

                // Another context, because the one above holds the account with the address of before.
                using var linkContext = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false);
                var link = await linkContext.GetAccountExternalLinkAsync(accountId, AccountLinkService.EMailProvider, cancellationToken).ConfigureAwait(false);
                if (link is null)
                {
                    link = linkContext.CreateNew<AccountExternalLink>();
                    link.AccountId = accountId;
                    link.Provider = AccountLinkService.EMailProvider;
                }

                link.ExternalUserId = accountId.ToString("N");
                link.ExternalUserName = content.EMail;
                link.LinkedAt = time.GetUtcNow().UtcDateTime;
                await linkContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return AdminReadResult.From(new { loginName = account.LoginName, status = "confirmed" });
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sends a letter with the links for a new password to the confirmed address of an account.</summary>
    /// <param name="loginNameOrEMail">The login name, or the confirmed address of one or more accounts.</param>
    /// <param name="language">The language of the letter: <c>en</c>, <c>ru</c> or <c>ka</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Always the same status, so nobody finds out with it which accounts exist or have a confirmed address.</returns>
    [AdminOperation("Registration", ReadOnly = false)]
    [NotExposedToAgents(NotExposedReason)]
    public async ValueTask<JsonObject> RequestRecoveryAsync(string loginNameOrEMail, string? language, CancellationToken cancellationToken)
    {
        await executor.RequireAsync(AdminRoles.Registration, cancellationToken).ConfigureAwait(false);
        this.RequireConfigured();
        using var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false);
        var accounts = await FindConfirmedAccountsAsync(context, loginNameOrEMail, cancellationToken).ConfigureAwait(false);
        if (accounts.Count > 0)
        {
            await executor.ExecuteAsync(
                AdminRoles.Registration,
                "accounts_send_password_recovery",
                new { loginNames = accounts.Select(account => account.LoginName) },
                _ =>
                {
                    var protector = this.CreateProtector("Recover");
                    var links = accounts.Select(account => (account.LoginName, protector.Protect(
                        JsonSerializer.Serialize(new LinkContent(account.LoginName, account.EMail, OwnAccountOperations.CreateStamp(account), account.EMail)),
                        RecoveryValidity))).ToList();
                    var isSent = letters.TryAdd(new AccountLetterWriter(settings).WriteRecovery(accounts[0].EMail, language, links));
                    return ValueTask.FromResult(AdminReadResult.From(new { status = isSent ? "sent" : "limit_reached" }));
                },
                cancellationToken).ConfigureAwait(false);
        }

        return AdminReadResult.From(new { status = "accepted" });
    }

    /// <summary>Sets a new password with the link of a letter of <see cref="RequestRecoveryAsync"/>.</summary>
    /// <param name="token">The token of the link; never recorded.</param>
    /// <param name="newPassword">The new password; never recorded.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login name of the account.</returns>
    [AdminOperation("Registration", ReadOnly = false)]
    [NotExposedToAgents(NotExposedReason)]
    public async ValueTask<JsonObject> RecoverPasswordAsync(string token, string newPassword, CancellationToken cancellationToken)
    {
        await executor.RequireAsync(AdminRoles.Registration, cancellationToken).ConfigureAwait(false);
        var content = this.ReadToken("Recover", token);
        return await executor.ExecuteAsync(
            AdminRoles.Registration,
            "accounts_recover_password",
            new { loginName = content.LoginName },
            async _ =>
            {
                if (newPassword.Length is < 3 or > 20 || newPassword.Any(c => c is < ' ' or > '~'))
                {
                    throw new AdminOperationException($"The {nameof(newPassword)} must contain 3-20 printable ASCII characters.", AdminOperationErrorKind.InvalidInput);
                }

                if (string.Equals(newPassword, content.LoginName, StringComparison.OrdinalIgnoreCase))
                {
                    throw new AdminOperationException($"The {nameof(newPassword)} must not be the login name.", AdminOperationErrorKind.InvalidInput);
                }

                using var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false);
                var account = await GetAccountAsync(context, content, cancellationToken).ConfigureAwait(false);
                if (!IsSameAddress(account.EMail, content.EMail) || !await IsConfirmedAsync(context, account, cancellationToken).ConfigureAwait(false))
                {
                    throw new AdminOperationException(InvalidLink, AdminOperationErrorKind.InvalidInput);
                }

                return await OfflinePasswordReplacement.TryReplaceAsync(context, login, account.GetId(), account.LoginName, newPassword).ConfigureAwait(false) switch
                {
                    true => AdminReadResult.From(new { loginName = account.LoginName, status = "password_changed" }),
                    false => throw new AdminOperationException(InvalidLink, AdminOperationErrorKind.InvalidInput),
                    null => throw new AdminOperationException("The account is online. Leave the game first.", AdminOperationErrorKind.Conflict),
                };
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static bool IsSameAddress(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool IsValidAddress(string address)
        => address.Length is > 0 and <= MaximumAddressLength && address.All(c => c is > ' ' and <= '~')
            && MailAddress.TryCreate(address, out var parsed) && parsed.Address == address;

    private static async ValueTask<bool> IsConfirmedAsync(IPlayerContext context, Account account, CancellationToken cancellationToken)
        => IsConfirmed(account, await context.GetAccountExternalLinkAsync(account.GetId(), AccountLinkService.EMailProvider, cancellationToken).ConfigureAwait(false));

    /// <summary>Gets the account of a link, if its password is still the one of the time when the letter was sent.</summary>
    private static async ValueTask<Account> GetAccountAsync(IPlayerContext context, LinkContent content, CancellationToken cancellationToken)
        => await context.GetAccountByLoginNameAsync(content.LoginName, cancellationToken).ConfigureAwait(false) is { } account
            && !OwnAccountOperations.IsPrivileged(account.State)
            && OwnAccountOperations.CreateStamp(account) == content.Stamp
                ? account
                : throw new AdminOperationException(InvalidLink, AdminOperationErrorKind.InvalidInput);

    private static async ValueTask<IReadOnlyList<Account>> FindConfirmedAccountsAsync(IPlayerContext context, string loginNameOrEMail, CancellationToken cancellationToken)
    {
        var loginNames = new List<string>();
        if (loginNameOrEMail.Contains('@'))
        {
            var links = await context.GetAccountExternalLinksByUserNameAsync(AccountLinkService.EMailProvider, loginNameOrEMail, cancellationToken).ConfigureAwait(false);
            foreach (var link in links.OrderByDescending(link => link.LinkedAt).Take(MaximumAccountsPerLetter))
            {
                if (await context.GetAccountLoginAsync(link.AccountId, cancellationToken).ConfigureAwait(false) is { } found)
                {
                    loginNames.Add(found.LoginName);
                }
            }
        }
        else
        {
            loginNames.Add(loginNameOrEMail);
        }

        var accounts = new List<Account>();
        foreach (var loginName in loginNames)
        {
            if (await context.GetAccountByLoginNameAsync(loginName, cancellationToken).ConfigureAwait(false) is { } account
                && !OwnAccountOperations.IsPrivileged(account.State)
                && await IsConfirmedAsync(context, account, cancellationToken).ConfigureAwait(false))
            {
                accounts.Add(account);
            }
        }

        return accounts;
    }

    private void RequireConfigured()
    {
        if (!settings.IsConfigured)
        {
            throw new AdminOperationException($"The {AccountMailSettings.SectionName} settings are missing, so no letters can be sent.", AdminOperationErrorKind.Unavailable);
        }
    }

    private ITimeLimitedDataProtector CreateProtector(string purpose)
        => dataProtection.CreateProtector("MUnique.OpenMU.AccountMail", purpose).ToTimeLimitedDataProtector();

    private LinkContent ReadToken(string purpose, string token)
    {
        try
        {
            return JsonSerializer.Deserialize<LinkContent>(this.CreateProtector(purpose).Unprotect(token))!;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException)
        {
            throw new AdminOperationException(InvalidLink, AdminOperationErrorKind.InvalidInput);
        }
    }

    private async ValueTask<IPlayerContext> CreateContextAsync(CancellationToken cancellationToken)
        => persistence.CreateNewPlayerContext(await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false));

    /// <summary>The content of a link.</summary>
    /// <param name="LoginName">The login name of the account.</param>
    /// <param name="EMail">The address to which the letter was sent.</param>
    /// <param name="Stamp">The stamp of the password at that time.</param>
    /// <param name="CurrentEMail">The address of the account at that time.</param>
    private sealed record LinkContent(string LoginName, string EMail, string Stamp, string CurrentEMail);
}
