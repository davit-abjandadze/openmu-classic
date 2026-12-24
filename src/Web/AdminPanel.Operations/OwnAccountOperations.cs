// <copyright file="OwnAccountOperations.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.AccountLinking;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Legend;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Operations.AccountMail;

/// <summary>Lets the website show players their own account, after they gave its password.</summary>
/// <param name="persistence">The persistence provider.</param>
/// <param name="configurations">The shared configuration source.</param>
/// <param name="login">The login server.</param>
/// <param name="mailSettings">The settings of the letters to players.</param>
/// <param name="executor">The authorization and audit service.</param>
/// <remarks>
/// It needs only the <see cref="AdminRoles.Registration"/> role, like the registration itself. The API key of
/// the website isn't enough to read an account: each call needs the password, or the stamp which only the
/// right password gives. The stamp changes with the password, so a password change ends all sessions.
/// Accounts of game masters and other privileged accounts are never shown.
/// </remarks>
public sealed class OwnAccountOperations(IPersistenceContextProvider persistence, IDataSource<GameConfiguration> configurations, ILoginServer login, AccountMailSettings mailSettings, AdminOperationExecutor executor)
{
    private const string NotExposedReason = "Players see their own account on the website with their password. Agents read accounts with accounts_get.";

    /// <summary>Checks the password of an account.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="password">The password; never recorded.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login name and the stamp, with which <see cref="GetAsync"/> shows the account.</returns>
    [AdminOperation("Registration")]
    [NotExposedToAgents(NotExposedReason)]
    public async ValueTask<JsonObject> SignInAsync(string loginName, string password, CancellationToken cancellationToken)
    {
        await executor.RequireAsync(AdminRoles.Registration, cancellationToken).ConfigureAwait(false);
        using var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false);
        var account = await AuthenticateAsync(context, loginName, password, cancellationToken).ConfigureAwait(false);
        return AdminReadResult.From(new { loginName = account.LoginName, stamp = CreateStamp(account) });
    }

    /// <summary>Reads the account of a signed in player.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The e-mail address, the statuses, the characters and the Discord link of the account.</returns>
    [AdminOperation("Registration")]
    [NotExposedToAgents(NotExposedReason)]
    public async ValueTask<JsonObject> GetAsync(string loginName, string stamp, CancellationToken cancellationToken)
    {
        await executor.RequireAsync(AdminRoles.Registration, cancellationToken).ConfigureAwait(false);
        using var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false);
        var account = await context.GetAccountByLoginNameAsync(loginName, cancellationToken).ConfigureAwait(false);
        if (account is null || IsPrivileged(account.State)
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(stamp), Encoding.UTF8.GetBytes(CreateStamp(account))))
        {
            throw new AdminOperationException("The session is over. Sign in again.", AdminOperationErrorKind.InvalidInput);
        }

        var now = DateTime.UtcNow;
        var online = (await login.GetSnapshotAsync().ConfigureAwait(false)).Keys.Contains(account.LoginName, StringComparer.OrdinalIgnoreCase);
        var link = await context.GetAccountExternalLinkAsync(account.GetId(), AccountLinkService.DiscordProvider, cancellationToken).ConfigureAwait(false);
        var eMailLink = await context.GetAccountExternalLinkAsync(account.GetId(), AccountLinkService.EMailProvider, cancellationToken).ConfigureAwait(false);
        return AdminReadResult.From(new
        {
            loginName = account.LoginName,
            state = account.State.ToString(),
            registeredUtc = AsUtc(account.RegistrationDate),
            online,
            eMail = new { address = account.EMail, confirmed = AccountMailOperations.IsConfirmed(account, eMailLink), canConfirm = mailSettings.IsConfigured },
            vip = await GetStatusAsync(context, account, Stats.IsVip.Id, now, cancellationToken).ConfigureAwait(false),
            legend = await GetStatusAsync(context, account, LegendPlugIn.Status.Id, now, cancellationToken).ConfigureAwait(false),
            discord = link?.ExternalUserId is null ? null : new { userName = link.ExternalUserName, characterName = link.CharacterName },
            characters = OrderByStrength(account.Characters).Take(AdminReadResult.MaximumRows).Select(c => new
            {
                name = c.Name,
                characterClass = c.CharacterClass?.Name.ToString(),
                level = GetValue(c, Stats.Level.Id),
                resets = GetValue(c, Stats.Resets.Id),
                createdUtc = AsUtc(c.CreateDate),
            }),
        });
    }

    /// <summary>Creates the one-time code with which the owner links a Discord user to the account.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="password">The password; never recorded.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The code and the minutes in which it has to be used.</returns>
    /// <remarks>
    /// It needs the password and not just the stamp: a linked Discord user can set a new password, so an open
    /// session on a shared computer must not be enough to take the account over.
    /// </remarks>
    [AdminOperation("Registration", ReadOnly = false)]
    [NotExposedToAgents(NotExposedReason)]
    public async ValueTask<JsonObject> CreateDiscordCodeAsync(string loginName, string password, CancellationToken cancellationToken)
    {
        // The code is a secret, so it's not a part of the audited result.
        var code = string.Empty;
        await executor.ExecuteAsync(
            AdminRoles.Registration,
            "accounts_create_discord_code",
            new { loginName },
            async _ =>
            {
                using var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false);
                var account = await AuthenticateAsync(context, loginName, password, cancellationToken).ConfigureAwait(false);
                var link = await context.GetAccountExternalLinkAsync(account.GetId(), AccountLinkService.DiscordProvider, cancellationToken).ConfigureAwait(false);
                var characterName = link?.CharacterName ?? OrderByStrength(account.Characters).FirstOrDefault()?.Name;
                var configuration = await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
                var service = new AccountLinkService(() => persistence.CreateNewPlayerContext(configuration));
                code = await service.CreateCodeAsync(account.GetId(), AccountLinkService.DiscordProvider, characterName).ConfigureAwait(false);
                return AdminReadResult.From(new { loginName = account.LoginName, status = "code_created" });
            },
            cancellationToken).ConfigureAwait(false);
        return AdminReadResult.From(new { code, validMinutes = (int)AccountLinkService.CodeValidity.TotalMinutes });
    }

    /// <summary>Creates the stamp: it proves that the password was given, but neither it nor its hash can be derived from it.</summary>
    /// <param name="account">The account.</param>
    /// <returns>The stamp.</returns>
    internal static string CreateStamp(Account account)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"own-account:{account.GetId():N}:{account.PasswordHash}")));

    /// <summary>Gets the account, if the password is right and it isn't a privileged one.</summary>
    /// <param name="context">The persistence context.</param>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="password">The password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account.</returns>
    internal static async ValueTask<Account> AuthenticateAsync(IPlayerContext context, string loginName, string password, CancellationToken cancellationToken)
    {
        var account = string.IsNullOrEmpty(password)
            ? null
            : await context.GetAccountByLoginNameAsync(loginName, password, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            throw new AdminOperationException("The login or the password is wrong.", AdminOperationErrorKind.InvalidInput);
        }

        if (IsPrivileged(account.State))
        {
            throw new AdminOperationException("This account can only be managed by an administrator.", AdminOperationErrorKind.Forbidden);
        }

        return account;
    }

    /// <summary>Gets whether an account can only be managed by an administrator, e.g. because it's one of a game master.</summary>
    /// <param name="state">The state of the account.</param>
    /// <returns><c>true</c>, if it's privileged.</returns>
    internal static bool IsPrivileged(AccountState state) => state is not (AccountState.Normal or AccountState.Banned or AccountState.TemporarilyBanned);

    private static async ValueTask<object?> GetStatusAsync(IPlayerContext context, Account account, Guid attributeId, DateTime now, CancellationToken cancellationToken)
    {
        var ends = await context.GetValidAttributeGrantEndsAsync([account.LoginName], attributeId, now, cancellationToken).ConfigureAwait(false);
        return ends.TryGetValue(account.LoginName, out var end)
            ? new { untilUtc = end is { } value ? AsUtc(value) : (DateTime?)null, permanent = end is null }
            : null;
    }

    private static IEnumerable<Character> OrderByStrength(IEnumerable<Character> characters)
        => characters.OrderByDescending(c => GetValue(c, Stats.Resets.Id)).ThenByDescending(c => GetValue(c, Stats.Level.Id)).ThenBy(c => c.Name, StringComparer.Ordinal);

    private static int GetValue(Character character, Guid attributeId)
        => (int)(character.Attributes.FirstOrDefault(a => a.Definition?.Id == attributeId)?.Value ?? 0);

    /// <summary>A loaded timestamp may come back as a local or an unspecified one.</summary>
    private static DateTime AsUtc(DateTime value)
        => value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();

    private async ValueTask<IPlayerContext> CreateContextAsync(CancellationToken cancellationToken)
        => persistence.CreateNewPlayerContext(await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false));
}
