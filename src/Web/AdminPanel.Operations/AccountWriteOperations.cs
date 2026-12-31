// <copyright file="AccountWriteOperations.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations;

using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using System.Threading;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.AccountLinking;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.FarmReturn;
using MUnique.OpenMU.GameLogic.Legend;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.API;

/// <summary>Creates accounts and changes offline accounts without exposing credentials.</summary>
/// <param name="persistence">The persistence provider.</param>
/// <param name="configurations">The shared configuration source.</param>
/// <param name="login">The login server.</param>
/// <param name="executor">The authorization and audit service.</param>
public sealed class AccountWriteOperations(IPersistenceContextProvider persistence, IDataSource<GameConfiguration> configurations, ILoginServer login, AdminOperationExecutor executor)
{
    /// <summary>The maximum number of days by which a VIP status can be extended at once.</summary>
    public const int MaximumVipDays = 3650;

    /// <summary>Creates a normal account using the public registration API's validation.</summary>
    /// <param name="loginName">The new login name.</param>
    /// <param name="password">The initial password; never recorded in the audit trail.</param>
    /// <param name="email">The optional email address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the account was created or already exists.</returns>
    /// <remarks>
    /// It needs only the <see cref="AdminRoles.Registration"/> role, which an operator has as well,
    /// so that the API key of a registration website can't change anything else.
    /// </remarks>
    [AdminOperation("Registration", ReadOnly = false)]
    public ValueTask<JsonObject> CreateAsync(string loginName, string password, string? email, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Registration,
            "accounts_create",
            new { loginName, hasEmail = !string.IsNullOrEmpty(email) },
            async _ =>
            {
                var registration = new AccountRegistration { LoginName = loginName, Password = password, EMail = email };
                var validation = new List<ValidationResult>();
                if (!Validator.TryValidateObject(registration, new ValidationContext(registration), validation, true))
                {
                    throw new AdminOperationException($"Use a printable ASCII login of 3-10 characters, a printable ASCII {nameof(password)} of 3-20 characters and a valid optional email address.", AdminOperationErrorKind.InvalidInput);
                }

                var config = await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
                using var context = persistence.CreateNewPlayerContext(config);
                if (await context.GetAccountByLoginNameAsync(loginName, cancellationToken).ConfigureAwait(false) is not null)
                {
                    return AdminReadResult.From(new { status = "already_exists", loginName });
                }

                var account = context.CreateNew<Account>();
                account.LoginName = loginName;
                account.EMail = email ?? string.Empty;
                account.PasswordHash = BCrypt.Net.BCrypt.HashPassword(password);
                account.State = AccountState.Normal;
                account.RegistrationDate = DateTime.UtcNow;
                try
                {
                    await SaveAsync(context, cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    using var check = persistence.CreateNewPlayerContext(config);
                    if (await check.GetAccountByLoginNameAsync(loginName, cancellationToken).ConfigureAwait(false) is not null)
                    {
                        return AdminReadResult.From(new { status = "already_exists", loginName });
                    }

                    throw;
                }

                return AdminReadResult.From(new { status = "created", loginName });
            },
            cancellationToken);

    /// <summary>Changes an offline account's state with a mandatory audit reason.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="state">The requested state.</param>
    /// <param name="reason">The audit reason.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new state.</returns>
    [AdminOperation(AdminRole.Operator, ReadOnly = false)]
    public ValueTask<JsonObject> SetStateAsync(string loginName, AccountState state, string reason, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Operator,
            "accounts_set_state",
            new { loginName, state = state.ToString(), reason },
            async _ =>
            {
                ValidateReason(reason);
                if (!Enum.IsDefined(state))
                {
                    throw new AdminOperationException("Unknown account state.", AdminOperationErrorKind.InvalidInput);
                }

                using var context = persistence.CreateNewPlayerContext(await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false));
                var account = await context.GetAccountByLoginNameAsync(loginName, cancellationToken).ConfigureAwait(false)
                    ?? throw new AdminOperationException("Account not found.", AdminOperationErrorKind.InvalidInput);
                await this.RequireOfflineAsync(account.LoginName).ConfigureAwait(false);
                if (IsPrivileged(account.State) || IsPrivileged(state))
                {
                    await executor.RequireAsync(AdminRoles.Administrator, cancellationToken).ConfigureAwait(false);
                }

                account.State = state;
                await SaveAsync(context, cancellationToken).ConfigureAwait(false);
                return AdminReadResult.From(new { loginName = account.LoginName, state = state.ToString() });
            },
            cancellationToken);

    /// <summary>Resets an offline account's password without returning or auditing the secret.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="password">The new password.</param>
    /// <param name="reason">The audit reason.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A success status with no credentials.</returns>
    [AdminOperation(AdminRole.Operator, ReadOnly = false)]
    public ValueTask<JsonObject> ResetPasswordAsync(string loginName, string password, string reason, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Operator,
            "accounts_reset_password",
            new { loginName, reason },
            async _ =>
            {
                ValidateReason(reason);
                if (password.Length is < 3 or > 20 || password.Any(c => c is < ' ' or > '~'))
                {
                    throw new AdminOperationException($"The {nameof(password)} must contain 3-20 printable ASCII characters.", AdminOperationErrorKind.InvalidInput);
                }

                using var context = persistence.CreateNewPlayerContext(await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false));
                var account = await context.GetAccountByLoginNameAsync(loginName, cancellationToken).ConfigureAwait(false)
                    ?? throw new AdminOperationException("Account not found.", AdminOperationErrorKind.InvalidInput);
                await this.RequireOfflineAsync(account.LoginName).ConfigureAwait(false);
                if (IsPrivileged(account.State))
                {
                    await executor.RequireAsync(AdminRoles.Administrator, cancellationToken).ConfigureAwait(false);
                }

                account.PasswordHash = BCrypt.Net.BCrypt.HashPassword(password);
                await SaveAsync(context, cancellationToken).ConfigureAwait(false);
                return AdminReadResult.From(new { loginName = account.LoginName, status = "password_reset" });
            },
            cancellationToken);

    /// <summary>Changes the password of an offline account for its owner, who has to know the current password.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="currentPassword">The current password; never recorded in the audit trail.</param>
    /// <param name="newPassword">The new password; never recorded in the audit trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A success status with no credentials.</returns>
    /// <remarks>
    /// It needs only the <see cref="AdminRoles.Registration"/> role, so that the website where players
    /// registered can offer it, too. An unknown login and a wrong password give the same error, so it
    /// can't be used to find out which logins exist. The password of a game master or another privileged
    /// account can't be changed this way, only with <see cref="ResetPasswordAsync"/>.
    /// </remarks>
    [AdminOperation("Registration", ReadOnly = false)]
    [NotExposedToAgents("Players change their own password on the website. Agents reset a password with accounts_reset_password.")]
    public ValueTask<JsonObject> ChangePasswordAsync(string loginName, string currentPassword, string newPassword, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Registration,
            "accounts_change_password",
            new { loginName },
            async _ =>
            {
                if (newPassword.Length is < 3 or > 20 || newPassword.Any(c => c is < ' ' or > '~'))
                {
                    throw new AdminOperationException($"The {nameof(newPassword)} must contain 3-20 printable ASCII characters.", AdminOperationErrorKind.InvalidInput);
                }

                using var context = persistence.CreateNewPlayerContext(await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false));
                var account = await context.GetAccountByLoginNameAsync(loginName, cancellationToken).ConfigureAwait(false);
                if (account is null || string.IsNullOrEmpty(currentPassword) || !BCrypt.Net.BCrypt.Verify(currentPassword, account.PasswordHash))
                {
                    throw new AdminOperationException("The login or the current password is wrong.", AdminOperationErrorKind.InvalidInput);
                }

                if (IsPrivileged(account.State))
                {
                    throw new AdminOperationException("The password of this account can only be changed by an administrator.", AdminOperationErrorKind.Forbidden);
                }

                await this.RequireOfflineAsync(account.LoginName).ConfigureAwait(false);
                account.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
                await SaveAsync(context, cancellationToken).ConfigureAwait(false);
                return AdminReadResult.From(new { loginName = account.LoginName, status = "password_changed" });
            },
            cancellationToken);

    /// <summary>Gives an offline account the VIP status for some days, or extends its current VIP status by them.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="days">The number of days, 1 to <see cref="MaximumVipDays"/>.</param>
    /// <param name="reason">The audit reason.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The timestamp (UTC) until which the account is a VIP.</returns>
    /// <remarks>
    /// The VIP status is a grant of <see cref="Stats.IsVip"/>. An existing grant is extended instead of adding
    /// another one, because several grants add up, which would raise the VIP level. A still valid grant is
    /// extended from its end, an expired one from now. A grant without an end stays as it is.
    /// </remarks>
    [AdminOperation(AdminRole.Operator, ReadOnly = false)]
    public ValueTask<JsonObject> GrantVipAsync(string loginName, int days, string reason, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Operator,
            "accounts_grant_vip",
            new { loginName, days, reason },
            async _ =>
            {
                ValidateReason(reason);
                return await this.ExtendVipAsync(context => context.GetAccountByLoginNameAsync(loginName, cancellationToken), days, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);

    /// <summary>
    /// Gives the offline account of a character the VIP status for some days, or extends it, as the reward of a donation.
    /// </summary>
    /// <param name="characterName">The exact name of a character of the account, which the donor entered.</param>
    /// <param name="days">The number of days, 1 to <see cref="MaximumVipDays"/>.</param>
    /// <param name="reference">The order of the donation, for the audit trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login name and the timestamp (UTC) until which the account is a VIP.</returns>
    /// <remarks>
    /// It needs only the <see cref="AdminRoles.CashShop"/> role, the role of payment integrations, so that the API key
    /// of a donation website can reward a payment without being able to change anything else. It works like
    /// <see cref="GrantVipAsync"/>, which an operator uses for manual grants.
    /// </remarks>
    [AdminOperation("CashShop", ReadOnly = false)]
    [NotExposedToAgents("It rewards payments which the donation website has received. Agents give VIP status with accounts_grant_vip.")]
    public ValueTask<JsonObject> GrantDonationVipAsync(string characterName, int days, string reference, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.CashShop,
            "donations_grant_vip",
            new { characterName, days, reference },
            async _ =>
            {
                ValidateDonationReference(reference);
                return await this.ExtendVipAsync(context => context.GetAccountByCharacterNameAsync(characterName, cancellationToken), days, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);

    /// <summary>
    /// Gives the offline account of a character the Legend status for some days, or extends it, as the reward of a donation.
    /// VIP days can be given together with it.
    /// </summary>
    /// <param name="characterName">The exact name of a character of the account, which the donor entered.</param>
    /// <param name="days">The number of days of the Legend status, 1 to <see cref="MaximumVipDays"/>.</param>
    /// <param name="vipDays">The number of VIP days, 0 to <see cref="MaximumVipDays"/>.</param>
    /// <param name="reference">The order of the donation, for the audit trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login name and the timestamps (UTC) until which the account is a Legend and a VIP.</returns>
    /// <remarks>
    /// It needs only the <see cref="AdminRoles.CashShop"/> role, like <see cref="GrantDonationVipAsync"/>. Both statuses of a
    /// package are saved at once, so that an order is either rewarded completely or not at all.
    /// </remarks>
    [AdminOperation("CashShop", ReadOnly = false)]
    [NotExposedToAgents("It rewards payments which the donation website has received.")]
    public ValueTask<JsonObject> GrantDonationLegendAsync(string characterName, int days, int vipDays, string reference, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.CashShop,
            "donations_grant_legend",
            new { characterName, days, vipDays, reference },
            async _ =>
            {
                var (loginName, legendUntil, vipUntil) = await this.ExtendDonationStatusAsync(LegendPlugIn.Status, characterName, days, vipDays, reference, cancellationToken).ConfigureAwait(false);
                return AdminReadResult.From(new { loginName, legendUntil, vipUntil });
            },
            cancellationToken);

    /// <summary>
    /// Gives the offline account of a character the buff against monsters for some days, or extends it, as the reward of a donation.
    /// VIP days can be given together with it.
    /// </summary>
    /// <param name="characterName">The exact name of a character of the account, which the donor entered.</param>
    /// <param name="days">The number of days of the buff, 1 to <see cref="MaximumVipDays"/>.</param>
    /// <param name="vipDays">The number of VIP days, 0 to <see cref="MaximumVipDays"/>.</param>
    /// <param name="reference">The order of the donation, for the audit trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login name and the timestamps (UTC) until which the account has the buff and is a VIP.</returns>
    /// <remarks>
    /// Like <see cref="GrantDonationLegendAsync"/>, but for the status of the <see cref="PveBuffPlugIn"/>.
    /// </remarks>
    [AdminOperation("CashShop", ReadOnly = false)]
    [NotExposedToAgents("It rewards payments which the donation website has received.")]
    public ValueTask<JsonObject> GrantDonationPveBuffAsync(string characterName, int days, int vipDays, string reference, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.CashShop,
            "donations_grant_pve_buff",
            new { characterName, days, vipDays, reference },
            async _ =>
            {
                var (loginName, pveBuffUntil, vipUntil) = await this.ExtendDonationStatusAsync(PveBuffPlugIn.Status, characterName, days, vipDays, reference, cancellationToken).ConfigureAwait(false);
                return AdminReadResult.From(new { loginName, pveBuffUntil, vipUntil });
            },
            cancellationToken);

    /// <summary>
    /// Unlocks inventory extensions of an offline character as the reward of a donation, like the same number
    /// of Magic Backpacks which the character used.
    /// </summary>
    /// <param name="characterName">The exact name of the character, which the donor entered.</param>
    /// <param name="count">The number of extensions; together with the unlocked ones at most <see cref="InventoryConstants.MaximumNumberOfExtensions"/>.</param>
    /// <param name="reference">The order of the donation, for the audit trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login name and the number of inventory extensions which the character has now.</returns>
    /// <remarks>
    /// It needs only the <see cref="AdminRoles.CashShop"/> role, like <see cref="GrantDonationVipAsync"/>.
    /// The extensions are unlocked directly instead of putting Magic Backpacks into a storage, so the reward
    /// doesn't depend on free space and can't be traded on. A character which can't take all of them gets none,
    /// so that an order is either rewarded completely or not at all.
    /// </remarks>
    [AdminOperation("CashShop", ReadOnly = false)]
    [NotExposedToAgents("It rewards payments which the donation website has received.")]
    public ValueTask<JsonObject> GrantDonationInventoryExtensionsAsync(string characterName, int count, string reference, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.CashShop,
            "donations_grant_inventory_extensions",
            new { characterName, count, reference },
            async _ =>
            {
                ValidateDonationReference(reference);
                if (count < 1 || count > InventoryConstants.MaximumNumberOfExtensions)
                {
                    throw new AdminOperationException($"The {nameof(count)} must be between 1 and {InventoryConstants.MaximumNumberOfExtensions}.", AdminOperationErrorKind.InvalidInput);
                }

                using var context = persistence.CreateNewPlayerContext(await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false));
                var account = await context.GetAccountByCharacterNameAsync(characterName, cancellationToken).ConfigureAwait(false);
                var character = account?.Characters.FirstOrDefault(c => c.Name == characterName);
                if (account is null || character is null)
                {
                    throw new AdminOperationException("Character not found.", AdminOperationErrorKind.InvalidInput);
                }

                await this.RequireOfflineAsync(account.LoginName).ConfigureAwait(false);
                if (character.InventoryExtensions + count > InventoryConstants.MaximumNumberOfExtensions)
                {
                    throw new AdminOperationException(
                        $"The character has {character.InventoryExtensions} of {InventoryConstants.MaximumNumberOfExtensions} inventory extensions and can't take {count} more.",
                        AdminOperationErrorKind.InvalidInput);
                }

                character.InventoryExtensions += count;
                await SaveAsync(context, cancellationToken).ConfigureAwait(false);
                return AdminReadResult.From(new { loginName = account.LoginName, inventoryExtensions = character.InventoryExtensions });
            },
            cancellationToken);

    /// <summary>Extends the vault of an offline account as the reward of a donation, like a used Vault Expansion Certificate.</summary>
    /// <param name="loginName">The exact login name of the donor.</param>
    /// <param name="reference">The order of the donation, for the audit trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login name.</returns>
    /// <remarks>
    /// It needs only the <see cref="AdminRoles.CashShop"/> role, like <see cref="GrantDonationVipAsync"/>.
    /// A vault can be extended only once, so a second order is refused instead of being taken for nothing.
    /// </remarks>
    [AdminOperation("CashShop", ReadOnly = false)]
    [NotExposedToAgents("It rewards payments which the donation website has received.")]
    public ValueTask<JsonObject> GrantDonationVaultExpansionAsync(string loginName, string reference, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.CashShop,
            "donations_grant_vault_expansion",
            new { loginName, reference },
            async _ =>
            {
                ValidateDonationReference(reference);
                using var context = persistence.CreateNewPlayerContext(await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false));
                var account = await context.GetAccountByLoginNameAsync(loginName, cancellationToken).ConfigureAwait(false)
                    ?? throw new AdminOperationException("Account not found.", AdminOperationErrorKind.InvalidInput);
                await this.RequireOfflineAsync(account.LoginName).ConfigureAwait(false);
                if (account.IsVaultExtended)
                {
                    throw new AdminOperationException("The vault of the account is already extended.", AdminOperationErrorKind.InvalidInput);
                }

                account.IsVaultExtended = true;
                await SaveAsync(context, cancellationToken).ConfigureAwait(false);
                return AdminReadResult.From(new { loginName = account.LoginName });
            },
            cancellationToken);

    /// <summary>Unlocks the return to the hunting grounds for an offline account as the reward of a donation, forever.</summary>
    /// <param name="loginName">The exact login name of the donor.</param>
    /// <param name="reference">The order of the donation, for the audit trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login name.</returns>
    /// <remarks>
    /// It needs only the <see cref="AdminRoles.CashShop"/> role, like <see cref="GrantDonationVipAsync"/>.
    /// It has no end date, so a second order is refused instead of being taken for nothing.
    /// </remarks>
    [AdminOperation("CashShop", ReadOnly = false)]
    [NotExposedToAgents("It rewards payments which the donation website has received.")]
    public ValueTask<JsonObject> GrantDonationFarmReturnAsync(string loginName, string reference, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.CashShop,
            "donations_grant_farm_return",
            new { loginName, reference },
            async _ =>
            {
                ValidateDonationReference(reference);
                var config = await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
                using var context = persistence.CreateNewPlayerContext(config);
                var account = await context.GetAccountByLoginNameAsync(loginName, cancellationToken).ConfigureAwait(false)
                    ?? throw new AdminOperationException("Account not found.", AdminOperationErrorKind.InvalidInput);
                await this.RequireOfflineAsync(account.LoginName).ConfigureAwait(false);
                if (account.AttributeGrants.Any(g => g.Attribute == FarmReturnPlugIn.Status && g.ValidUntil is null))
                {
                    throw new AdminOperationException("The account has this already.", AdminOperationErrorKind.InvalidInput);
                }

                AddGrant(context, config, account, FarmReturnPlugIn.Status);
                await SaveAsync(context, cancellationToken).ConfigureAwait(false);
                return AdminReadResult.From(new { loginName = account.LoginName });
            },
            cancellationToken);

    /// <summary>Gives an offline character another name as the reward of a donation.</summary>
    /// <param name="loginName">The exact login name of the donor, who may only rename an own character.</param>
    /// <param name="characterName">The exact name of the character.</param>
    /// <param name="newName">The new name; the rules of the character creation apply to it.</param>
    /// <param name="reference">The order of the donation, for the audit trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login name and the new name of the character.</returns>
    /// <remarks>
    /// It needs only the <see cref="AdminRoles.CashShop"/> role, like <see cref="GrantDonationVipAsync"/>.
    /// Guilds, friends and letters refer to the character and not to its name, so they stay as they are.
    /// </remarks>
    [AdminOperation("CashShop", ReadOnly = false)]
    [NotExposedToAgents("It rewards payments which the donation website has received.")]
    public ValueTask<JsonObject> RenameDonationCharacterAsync(string loginName, string characterName, string newName, string reference, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.CashShop,
            "donations_rename_character",
            new { loginName, characterName, newName, reference },
            async _ =>
            {
                ValidateDonationReference(reference);
                var config = await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
                if (!config.IsValidCharacterName(newName) || newName == characterName)
                {
                    throw new AdminOperationException("The new name is not allowed.", AdminOperationErrorKind.InvalidInput);
                }

                using var context = persistence.CreateNewPlayerContext(config);
                var account = await context.GetAccountByCharacterNameAsync(characterName, cancellationToken).ConfigureAwait(false);
                var character = account?.Characters.FirstOrDefault(c => c.Name == characterName);
                if (account is null || character is null || account.LoginName != loginName)
                {
                    throw new AdminOperationException("Character not found.", AdminOperationErrorKind.InvalidInput);
                }

                await this.RequireOfflineAsync(account.LoginName).ConfigureAwait(false);

                // Names which differ only in upper and lower case count as the same, so only the character itself can have such a name.
                var isTaken = !string.Equals(newName, characterName, StringComparison.OrdinalIgnoreCase)
                    && await context.CharacterNameExistsAsync(newName, cancellationToken).ConfigureAwait(false);
                if (isTaken)
                {
                    throw CreateNameTakenException();
                }

                character.Name = newName;
                if (await context.GetAccountExternalLinkAsync(account.GetId(), AccountLinkService.DiscordProvider, cancellationToken).ConfigureAwait(false) is { } link
                    && link.CharacterName == characterName)
                {
                    link.CharacterName = newName;
                }

                try
                {
                    await SaveAsync(context, cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    // Somebody may have taken the name after the check above; the unique index of the names refuses it then.
                    using var check = persistence.CreateNewPlayerContext(config);
                    if (await check.GetAccountByCharacterNameAsync(characterName, cancellationToken).ConfigureAwait(false) is not null
                        && await check.GetAccountByCharacterNameAsync(newName, cancellationToken).ConfigureAwait(false) is not null)
                    {
                        throw CreateNameTakenException();
                    }

                    throw;
                }

                return AdminReadResult.From(new { loginName = account.LoginName, characterName = newName });
            },
            cancellationToken);

    /// <summary>Turns an offline character into another class as the reward of a donation, see <see cref="CharacterClassChange"/>.</summary>
    /// <param name="loginName">The exact login name of the donor, who may only change an own character.</param>
    /// <param name="characterName">The exact name of the character.</param>
    /// <param name="classNumber">The number of the new class, as at the creation of a character.</param>
    /// <param name="reference">The order of the donation, for the audit trail.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login name, the name of the character and the class which it has now.</returns>
    /// <remarks>
    /// It needs only the <see cref="AdminRoles.CashShop"/> role, like <see cref="GrantDonationVipAsync"/>.
    /// A refused change leaves the character as it is, so that an order is either rewarded completely or not at all.
    /// </remarks>
    [AdminOperation("CashShop", ReadOnly = false)]
    [NotExposedToAgents("It rewards payments which the donation website has received.")]
    public ValueTask<JsonObject> ChangeDonationCharacterClassAsync(string loginName, string characterName, byte classNumber, string reference, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.CashShop,
            "donations_change_class",
            new { loginName, characterName, classNumber, reference },
            async _ =>
            {
                ValidateDonationReference(reference);
                var config = await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
                using var context = persistence.CreateNewPlayerContext(config);
                var account = await context.GetAccountByCharacterNameAsync(characterName, cancellationToken).ConfigureAwait(false);
                var character = account?.Characters.FirstOrDefault(c => c.Name == characterName);
                if (account is null || character is null || account.LoginName != loginName)
                {
                    throw new AdminOperationException("Character not found.", AdminOperationErrorKind.InvalidInput);
                }

                await this.RequireOfflineAsync(account.LoginName).ConfigureAwait(false);
                var characterClass = await CharacterClassChange.ApplyAsync(context, config, account, character, classNumber).ConfigureAwait(false);
                await SaveAsync(context, cancellationToken).ConfigureAwait(false);
                return AdminReadResult.From(new { loginName = account.LoginName, characterName, characterClass = characterClass.Name.ToString() });
            },
            cancellationToken);

    /// <summary>Ends the VIP status of an offline account immediately.</summary>
    /// <param name="loginName">The exact login name.</param>
    /// <param name="reason">The audit reason.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of VIP grants which were ended.</returns>
    /// <remarks>
    /// The grants are kept with an end of now instead of being deleted, so that the player gets the message
    /// that the subscription is over when trying to join a VIP server, like after a regular expiry.
    /// </remarks>
    [AdminOperation(AdminRole.Operator, ReadOnly = false)]
    public ValueTask<JsonObject> RevokeVipAsync(string loginName, string reason, CancellationToken cancellationToken)
        => executor.ExecuteAsync(
            AdminRoles.Operator,
            "accounts_revoke_vip",
            new { loginName, reason },
            async _ =>
            {
                ValidateReason(reason);
                using var context = persistence.CreateNewPlayerContext(await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false));
                var account = await context.GetAccountByLoginNameAsync(loginName, cancellationToken).ConfigureAwait(false)
                    ?? throw new AdminOperationException("Account not found.", AdminOperationErrorKind.InvalidInput);
                await this.RequireOfflineAsync(account.LoginName).ConfigureAwait(false);

                var now = DateTime.UtcNow;
                var validGrants = GetVipGrants(account).Where(g => g.IsValidAt(now)).ToList();
                validGrants.ForEach(g => g.ValidUntil = now);
                if (validGrants.Count > 0)
                {
                    await SaveAsync(context, cancellationToken).ConfigureAwait(false);
                }

                return AdminReadResult.From(new { loginName = account.LoginName, endedGrants = validGrants.Count });
            },
            cancellationToken);

    /// <summary>Validates that an operational audit reason is bounded and nonempty.</summary>
    /// <param name="reason">The reason.</param>
    internal static void ValidateReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 1000)
        {
            throw new AdminOperationException($"An audit {nameof(reason)} of 1-1000 characters is required.", AdminOperationErrorKind.InvalidInput);
        }
    }

    private static void ValidateDonationReference(string reference)
    {
        if (string.IsNullOrWhiteSpace(reference) || reference.Length > 100)
        {
            throw new AdminOperationException($"A {nameof(reference)} of 1-100 characters is required.", AdminOperationErrorKind.InvalidInput);
        }
    }

    private static IEnumerable<AccountAttributeGrant> GetVipGrants(Account account) => account.AttributeGrants.Where(g => g.Attribute == Stats.IsVip);

    /// <summary>Extends the grant of a status by some days, or adds it, without saving it.</summary>
    /// <param name="context">The context which loaded the account.</param>
    /// <param name="config">The game configuration.</param>
    /// <param name="account">The offline account.</param>
    /// <param name="status">The attribute of the status, e.g. <see cref="Stats.IsVip"/>.</param>
    /// <param name="days">The number of days.</param>
    /// <returns>The extended grant.</returns>
    private static AccountAttributeGrant ExtendGrant(IContext context, GameConfiguration config, Account account, AttributeDefinition status, int days)
    {
        var now = DateTime.UtcNow;
        var grant = account.AttributeGrants.Where(g => g.Attribute == status).OrderByDescending(g => g.ValidUntil ?? DateTime.MaxValue).FirstOrDefault();
        if (grant is null)
        {
            grant = AddGrant(context, config, account, status);
            grant.ValidUntil = now;
        }

        if (grant.ValidUntil is { } validUntil)
        {
            // A loaded grant may come back with a local timestamp, which PostgreSQL refuses to save
            // and which would be compared with the wrong offset.
            validUntil = validUntil.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(validUntil, DateTimeKind.Utc) : validUntil.ToUniversalTime();
            grant.ValidUntil = (validUntil > now ? validUntil : now).AddDays(days);
        }

        return grant;
    }

    /// <summary>Adds the grant of a status without an end date, without saving it.</summary>
    /// <param name="context">The context which loaded the account.</param>
    /// <param name="config">The game configuration.</param>
    /// <param name="account">The offline account.</param>
    /// <param name="status">The attribute of the status.</param>
    /// <returns>The added grant.</returns>
    private static AccountAttributeGrant AddGrant(IContext context, GameConfiguration config, Account account, AttributeDefinition status)
    {
        var grant = context.CreateNew<AccountAttributeGrant>();
        grant.Attribute = config.Attributes.FirstOrDefault(a => a == status)
            ?? throw new AdminOperationException($"The game configuration has no attribute '{status.Designation}'.");
        grant.Value = 1;
        account.AttributeGrants.Add(grant);
        return grant;
    }

    private static bool IsPrivileged(AccountState state) => state is not (AccountState.Normal or AccountState.Banned or AccountState.TemporarilyBanned);

    private static AdminOperationException CreateNameTakenException()
        => new("The new name is already taken.", AdminOperationErrorKind.InvalidInput);

    private static async ValueTask SaveAsync(IContext context, CancellationToken cancellationToken)
    {
        if (!await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false))
        {
            throw new AdminOperationException("The account change could not be saved.");
        }
    }

    /// <summary>Extends the VIP grant of an offline account by some days, see <see cref="GrantVipAsync"/>.</summary>
    /// <param name="loadAccount">Loads the account from the given context.</param>
    /// <param name="days">The number of days.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login name and the timestamp (UTC) until which the account is a VIP.</returns>
    private async ValueTask<JsonObject> ExtendVipAsync(Func<IPlayerContext, ValueTask<Account?>> loadAccount, int days, CancellationToken cancellationToken)
    {
        if (days is < 1 or > MaximumVipDays)
        {
            throw new AdminOperationException($"The {nameof(days)} must be between 1 and {MaximumVipDays}.", AdminOperationErrorKind.InvalidInput);
        }

        var config = await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        using var context = persistence.CreateNewPlayerContext(config);
        var account = await loadAccount(context).ConfigureAwait(false)
            ?? throw new AdminOperationException("Account not found.", AdminOperationErrorKind.InvalidInput);
        await this.RequireOfflineAsync(account.LoginName).ConfigureAwait(false);

        var grant = ExtendGrant(context, config, account, Stats.IsVip, days);
        await SaveAsync(context, cancellationToken).ConfigureAwait(false);
        return AdminReadResult.From(new { loginName = account.LoginName, vipUntil = grant.ValidUntil, permanent = grant.ValidUntil is null });
    }

    /// <summary>Extends a status of the offline account of a character by some days as the reward of a donation, optionally together with VIP days.</summary>
    /// <param name="status">The attribute of the status.</param>
    /// <param name="characterName">The exact name of a character of the account.</param>
    /// <param name="days">The number of days of the status.</param>
    /// <param name="vipDays">The number of VIP days; <c>0</c> for none.</param>
    /// <param name="reference">The order of the donation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The login name and the timestamps (UTC) until which the account has the status and is a VIP.</returns>
    private async ValueTask<(string LoginName, DateTime? Until, DateTime? VipUntil)> ExtendDonationStatusAsync(AttributeDefinition status, string characterName, int days, int vipDays, string reference, CancellationToken cancellationToken)
    {
        ValidateDonationReference(reference);
        if (days is < 1 or > MaximumVipDays || vipDays is < 0 or > MaximumVipDays)
        {
            throw new AdminOperationException($"The {nameof(days)} must be between 1 and {MaximumVipDays}, and the {nameof(vipDays)} between 0 and {MaximumVipDays}.", AdminOperationErrorKind.InvalidInput);
        }

        var config = await configurations.GetOwnerAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        using var context = persistence.CreateNewPlayerContext(config);
        var account = await context.GetAccountByCharacterNameAsync(characterName, cancellationToken).ConfigureAwait(false)
            ?? throw new AdminOperationException("Account not found.", AdminOperationErrorKind.InvalidInput);
        await this.RequireOfflineAsync(account.LoginName).ConfigureAwait(false);

        var grant = ExtendGrant(context, config, account, status, days);
        var vip = vipDays > 0 ? ExtendGrant(context, config, account, Stats.IsVip, vipDays) : null;
        await SaveAsync(context, cancellationToken).ConfigureAwait(false);
        return (account.LoginName, grant.ValidUntil, vip?.ValidUntil);
    }

    private async ValueTask RequireOfflineAsync(string loginName)
    {
        if ((await login.GetSnapshotAsync().ConfigureAwait(false)).Keys.Contains(loginName, StringComparer.OrdinalIgnoreCase))
        {
            throw new AdminOperationException("The account is online. Use players_disconnect first, or players_ban to ban a live character.");
        }
    }
}
