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
using MUnique.OpenMU.GameLogic.FarmReturn;
using MUnique.OpenMU.GameLogic.Legend;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Operations.AccountMail;
using MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;

/// <summary>Lets the website show players their own account, after they gave its password.</summary>
/// <param name="persistence">The persistence provider.</param>
/// <param name="configurations">The shared configuration source.</param>
/// <param name="servers">The server registry.</param>
/// <param name="login">The login server.</param>
/// <param name="mailSettings">The settings of the letters to players.</param>
/// <param name="telegramBot">The Telegram bot for players.</param>
/// <param name="executor">The authorization and audit service.</param>
/// <remarks>
/// It needs only the <see cref="AdminRoles.Registration"/> role, like the registration itself. The API key of
/// the website isn't enough to read an account: each call needs the password, or the stamp which only the
/// right password gives. The stamp changes with the password, so a password change ends all sessions.
/// Accounts of game masters and other privileged accounts are never shown.
/// </remarks>
public sealed class OwnAccountOperations(IPersistenceContextProvider persistence, IDataSource<GameConfiguration> configurations, IServerProvider servers, ILoginServer login, AccountMailSettings mailSettings, PlayerTelegramBot telegramBot, AdminOperationExecutor executor)
{
    private const int MaximumReservationAttempts = 6;

    private const string NotExposedReason = "Players see their own account on the website with their password. Agents read accounts with accounts_get.";

    private static readonly TimeSpan ReservationRetryDelay = TimeSpan.FromMilliseconds(500);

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
        var account = await GetSignedInAsync(context, loginName, stamp, cancellationToken).ConfigureAwait(false);
        var now = DateTime.UtcNow;
        var online = (await login.GetSnapshotAsync().ConfigureAwait(false)).Keys.Contains(account.LoginName, StringComparer.OrdinalIgnoreCase);
        var link = await context.GetAccountExternalLinkAsync(account.GetId(), AccountLinkService.DiscordProvider, cancellationToken).ConfigureAwait(false);
        var telegramLink = await context.GetAccountExternalLinkAsync(account.GetId(), AccountLinkService.TelegramProvider, cancellationToken).ConfigureAwait(false);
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
            pveBuff = await GetStatusAsync(context, account, PveBuffPlugIn.Status.Id, now, cancellationToken).ConfigureAwait(false),
            isVaultExtended = account.IsVaultExtended,
            hasFarmReturn = await GetStatusAsync(context, account, FarmReturnPlugIn.Status.Id, now, cancellationToken).ConfigureAwait(false) is not null,
            discord = link?.ExternalUserId is null ? null : new { userName = link.ExternalUserName, characterName = link.CharacterName, notifications = GetNotifications(link) },
            telegram = new { available = telegramBot.UserName is not null, notifications = telegramLink?.ExternalUserId is null ? null : GetNotifications(telegramLink) },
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

    /// <summary>Logs the account of a signed in player out of the game; an offline session ends, too.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the account was in the game.</returns>
    /// <remarks>
    /// The stamp is enough: whoever has the password can do the same with a login into the game, and nothing gets
    /// lost, because the game server saves the progress like at every other logout.
    /// </remarks>
    [AdminOperation("Registration", ReadOnly = false)]
    [NotExposedToAgents("Players log themselves out on the website. Agents disconnect an account with players_disconnect.")]
    public ValueTask<JsonObject> LogOutOfGameAsync(string loginName, string stamp, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Registration,
            "accounts_log_out_of_game",
            new { loginName },
            async _ =>
            {
                using var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false);
                var account = await GetSignedInAsync(context, loginName, stamp, cancellationToken).ConfigureAwait(false);
                var server = await PlayerWriteOperations.FindServerAsync(servers, login, account.LoginName).ConfigureAwait(false);
                var loggedOut = server is not null && await server.LogOutAccountAsync(account.LoginName).ConfigureAwait(false);
                return AdminReadResult.From(new { loginName = account.LoginName, loggedOut });
            },
            cancellationToken);

    /// <summary>Moves a character of a signed in player to the town Lorencia, e.g. because it's stuck.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="characterName">The exact name of the character.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The status: <c>moved</c> in the game, <c>moved_offline</c>, <c>busy</c> or <c>other_character</c>.</returns>
    /// <remarks>
    /// The stamp is enough: whoever has the password can do the same in the game. A character in the game is moved
    /// by its game server; otherwise the saved one is changed, while the login of the account is blocked.
    /// </remarks>
    [AdminOperation("Registration", ReadOnly = false)]
    [NotExposedToAgents("Players move their own characters on the website. Agents change the place of a character with characters_update.")]
    public ValueTask<JsonObject> MoveCharacterToTownAsync(string loginName, string stamp, string characterName, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Registration,
            "accounts_move_character_to_town",
            new { loginName, characterName },
            async _ =>
            {
                Account account;
                using (var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false))
                {
                    account = await GetSignedInAsync(context, loginName, stamp, cancellationToken).ConfigureAwait(false);
                    GetOwnCharacter(account, characterName);
                }

                var server = await PlayerWriteOperations.FindServerAsync(servers, login, account.LoginName).ConfigureAwait(false);
                var result = server is null
                    ? TownMoveResult.NotInGame
                    : await server.MoveCharacterToTownAsync(account.LoginName, characterName).ConfigureAwait(false);
                if (result == TownMoveResult.NotInGame)
                {
                    await this.MoveSavedCharacterToTownAsync(account.LoginName, characterName, cancellationToken).ConfigureAwait(false);
                }

                var status = result switch
                {
                    TownMoveResult.NotInGame => "moved_offline",
                    TownMoveResult.Moved => "moved",
                    TownMoveResult.OtherCharacter => "other_character",
                    _ => "busy",
                };
                return AdminReadResult.From(new { loginName = account.LoginName, characterName, status });
            },
            cancellationToken);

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
                code = await (await this.CreateLinkServiceAsync(cancellationToken).ConfigureAwait(false)).CreateCodeAsync(account.GetId(), AccountLinkService.DiscordProvider, characterName).ConfigureAwait(false);
                return AdminReadResult.From(new { loginName = account.LoginName, status = "code_created" });
            },
            cancellationToken).ConfigureAwait(false);
        return AdminReadResult.From(new { code, validMinutes = (int)AccountLinkService.CodeValidity.TotalMinutes });
    }

    /// <summary>Creates the link to the Telegram bot, with which the owner gets messages about the characters of the account.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="language">The language of the website, which becomes the one of the messages.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The link, the message with which it also works by hand, and the minutes in which it has to be used.</returns>
    /// <remarks>
    /// The stamp is enough: unlike a Discord user, a Telegram chat only gets messages and can send the characters back to their
    /// hunting grounds. It can't change anything else.
    /// </remarks>
    [AdminOperation("Registration", ReadOnly = false)]
    [NotExposedToAgents(NotExposedReason)]
    public async ValueTask<JsonObject> CreateTelegramLinkAsync(string loginName, string stamp, string? language, CancellationToken cancellationToken)
    {
        var userName = telegramBot.UserName ?? throw new AdminOperationException("The Telegram bot isn't available.", AdminOperationErrorKind.Unavailable);

        // The code is a secret, so it's not a part of the audited result.
        var parameter = string.Empty;
        await executor.ExecuteAsync(
            AdminRoles.Registration,
            "accounts_create_telegram_link",
            new { loginName },
            async _ =>
            {
                using var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false);
                var account = await GetSignedInAsync(context, loginName, stamp, cancellationToken).ConfigureAwait(false);
                var characterName = OrderByStrength(account.Characters).FirstOrDefault()?.Name;
                var code = await (await this.CreateLinkServiceAsync(cancellationToken).ConfigureAwait(false)).CreateCodeAsync(account.GetId(), AccountLinkService.TelegramProvider, characterName).ConfigureAwait(false);
                parameter = PlayerTelegramCommands.CreateStartParameter(code, language);
                return AdminReadResult.From(new { loginName = account.LoginName, status = "link_created" });
            },
            cancellationToken).ConfigureAwait(false);
        return AdminReadResult.From(new
        {
            url = $"https://t.me/{userName}?start={parameter}",
            botName = userName,
            message = $"/start {parameter}",
            validMinutes = (int)AccountLinkService.CodeValidity.TotalMinutes,
        });
    }

    /// <summary>Ends the messages in Telegram about the characters of the account.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the account was linked.</returns>
    [AdminOperation("Registration", ReadOnly = false)]
    [NotExposedToAgents(NotExposedReason)]
    public ValueTask<JsonObject> UnlinkTelegramAsync(string loginName, string stamp, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Registration,
            "accounts_unlink_telegram",
            new { loginName },
            async _ =>
            {
                using var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false);
                var account = await GetSignedInAsync(context, loginName, stamp, cancellationToken).ConfigureAwait(false);
                var userId = await (await this.CreateLinkServiceAsync(cancellationToken).ConfigureAwait(false)).UnlinkAccountAsync(account.GetId(), AccountLinkService.TelegramProvider).ConfigureAwait(false);
                return AdminReadResult.From(new { loginName = account.LoginName, unlinked = userId is not null });
            },
            cancellationToken);

    /// <summary>Turns the messages about the characters of the account on or off.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="service">The service: <c>discord</c> or <c>telegram</c>.</param>
    /// <param name="type">The type of the messages: <c>death</c>, <c>restart</c> or, only in Telegram, <c>level</c>.</param>
    /// <param name="enabled">The new state.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The messages which are on now.</returns>
    [AdminOperation("Registration", ReadOnly = false)]
    [NotExposedToAgents(NotExposedReason)]
    public ValueTask<JsonObject> SetNotificationAsync(string loginName, string stamp, string service, string type, bool enabled, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Registration,
            "accounts_set_notification",
            new { loginName, service, type, enabled },
            async _ =>
            {
                var notificationType = AccountNotificationKeywords.Parse(type);
                var isKnown = notificationType switch
                {
                    AccountNotificationTypes.CharacterDied or AccountNotificationTypes.ServerRestart => service is AccountLinkService.DiscordProvider or AccountLinkService.TelegramProvider,
                    AccountNotificationTypes.MaximumLevelReached => service == AccountLinkService.TelegramProvider,
                    _ => false,
                };
                if (!isKnown)
                {
                    throw new AdminOperationException("There are no such messages.", AdminOperationErrorKind.InvalidInput);
                }

                using var context = await this.CreateContextAsync(cancellationToken).ConfigureAwait(false);
                var account = await GetSignedInAsync(context, loginName, stamp, cancellationToken).ConfigureAwait(false);
                var types = await (await this.CreateLinkServiceAsync(cancellationToken).ConfigureAwait(false)).SetNotificationAsync(account.GetId(), service, notificationType, enabled).ConfigureAwait(false)
                    ?? throw new AdminOperationException("The account isn't linked.", AdminOperationErrorKind.Conflict);
                return AdminReadResult.From(new { loginName = account.LoginName, notifications = GetNotifications(types) });
            },
            cancellationToken);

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

    /// <summary>Gets the account of a signed in player, if the stamp is still valid.</summary>
    /// <param name="context">The persistence context.</param>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="stamp">The stamp of <see cref="SignInAsync"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account.</returns>
    internal static async ValueTask<Account> GetSignedInAsync(IPlayerContext context, string loginName, string stamp, CancellationToken cancellationToken)
    {
        var account = await context.GetAccountByLoginNameAsync(loginName, cancellationToken).ConfigureAwait(false);
        if (account is null || IsPrivileged(account.State)
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(stamp), Encoding.UTF8.GetBytes(CreateStamp(account))))
        {
            throw new AdminOperationException("The session is over. Sign in again.", AdminOperationErrorKind.InvalidInput);
        }

        return account;
    }

    private static object GetNotifications(AccountExternalLink link) => GetNotifications(link.Notifications);

    private static object GetNotifications(AccountNotificationTypes types)
        => new
        {
            death = types.HasFlag(AccountNotificationTypes.CharacterDied),
            restart = types.HasFlag(AccountNotificationTypes.ServerRestart),
            level = types.HasFlag(AccountNotificationTypes.MaximumLevelReached),
        };

    private static Character GetOwnCharacter(Account account, string characterName)
        => account.Characters.FirstOrDefault(c => c.Name == characterName)
           ?? throw new AdminOperationException("The account has no such character.", AdminOperationErrorKind.Conflict);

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

    /// <summary>Changes the place of a saved character, while nobody can log in to the account.</summary>
    private async ValueTask MoveSavedCharacterToTownAsync(string loginName, string characterName, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(1));
        var reservationId = RandomNumberGenerator.GetInt32(byte.MaxValue + 1, int.MaxValue);
        try
        {
            // The login of an offline session, which just ended, may need a moment to end, too.
            var attempts = 1;
            while (!await login.TryReserveAccountAsync(loginName, reservationId).ConfigureAwait(false))
            {
                if (attempts++ == MaximumReservationAttempts)
                {
                    throw new AdminOperationException("The account is just being used. Try again in a moment.", AdminOperationErrorKind.Conflict);
                }

                await Task.Delay(ReservationRetryDelay, timeout.Token).ConfigureAwait(false);
            }

            // Loaded after the reservation: the game may have saved the character just before.
            var configuration = await configurations.GetOwnerAsync(cancellationToken: timeout.Token).ConfigureAwait(false);
            using var context = persistence.CreateNewPlayerContext(configuration);
            var account = await context.GetAccountByLoginNameAsync(loginName, timeout.Token).ConfigureAwait(false)
                ?? throw new AdminOperationException("The account no longer exists.", AdminOperationErrorKind.Conflict);
            if (!new MoveToTownAction().TryMoveSavedCharacter(GetOwnCharacter(account, characterName), configuration))
            {
                throw new AdminOperationException("The town isn't available.", AdminOperationErrorKind.Unavailable);
            }

            await AdminChangeExecution.SaveAsync(context, timeout.Token).ConfigureAwait(false);
        }
        finally
        {
            // Also after a lost answer: only the own reservation is released.
            await login.ReleaseAccountReservationAsync(loginName, reservationId).ConfigureAwait(false);
        }
    }

    private async ValueTask<AccountLinkService> CreateLinkServiceAsync(CancellationToken cancellationToken)
    {
        var configuration = await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        return new AccountLinkService(() => persistence.CreateNewPlayerContext(configuration));
    }

    private async ValueTask<IPlayerContext> CreateContextAsync(CancellationToken cancellationToken)
        => persistence.CreateNewPlayerContext(await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false));
}
