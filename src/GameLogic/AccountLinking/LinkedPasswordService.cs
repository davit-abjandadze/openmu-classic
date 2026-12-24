// <copyright file="LinkedPasswordService.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.AccountLinking;

using System.Security.Cryptography;
using System.Threading.Tasks;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;

/// <summary>
/// The result of <see cref="LinkedPasswordService.ResetAsync"/>.
/// </summary>
public enum LinkedPasswordStatus
{
    /// <summary>
    /// The account has a new password.
    /// </summary>
    Changed,

    /// <summary>
    /// The user isn't linked to an account.
    /// </summary>
    NotLinked,

    /// <summary>
    /// The account is logged in, or it's changed by an administrator at the moment.
    /// </summary>
    Online,

    /// <summary>
    /// The account belongs to a game master or is privileged otherwise, so only an administrator can change its password.
    /// </summary>
    NotAllowed,
}

/// <summary>
/// Sets a new random password for the account to which a user of an external service, e.g. Discord, is linked.
/// It's the way back to an account whose password was forgotten and which has no confirmed e-mail address.
/// </summary>
/// <param name="createContext">The function which creates a new persistence context.</param>
/// <param name="loginServer">The login server.</param>
public sealed class LinkedPasswordService(Func<IPlayerContext> createContext, ILoginServer loginServer)
{
    /// <summary>
    /// The characters of a password. Characters which are easily confused, like l and 1, are left out.
    /// </summary>
    private const string PasswordAlphabet = "abcdefghjkmnpqrstuvwxyz23456789";

    private const int PasswordLength = 10;

    /// <summary>
    /// Sets a new random password for the account of a linked user.
    /// </summary>
    /// <param name="provider">The name of the external service.</param>
    /// <param name="externalUserId">The identifier of the user in the external service.</param>
    /// <returns>The status, and the login name and the new password, if it was changed.</returns>
    public async ValueTask<(LinkedPasswordStatus Status, string? LoginName, string? Password)> ResetAsync(string provider, string externalUserId)
    {
        using var context = createContext();
        if (await context.GetAccountExternalLinkByUserAsync(provider, externalUserId).ConfigureAwait(false) is not { } link
            || await context.GetAccountLoginAsync(link.AccountId).ConfigureAwait(false) is not { } account)
        {
            return (LinkedPasswordStatus.NotLinked, null, null);
        }

        if (account.State is not (AccountState.Normal or AccountState.Banned or AccountState.TemporarilyBanned))
        {
            return (LinkedPasswordStatus.NotAllowed, account.LoginName, null);
        }

        var password = RandomNumberGenerator.GetString(PasswordAlphabet, PasswordLength);
        return await OfflinePasswordReplacement.TryReplaceAsync(context, loginServer, link.AccountId, account.LoginName, password).ConfigureAwait(false) switch
        {
            true => (LinkedPasswordStatus.Changed, account.LoginName, password),
            false => (LinkedPasswordStatus.NotLinked, null, null),
            null => (LinkedPasswordStatus.Online, account.LoginName, null),
        };
    }
}
