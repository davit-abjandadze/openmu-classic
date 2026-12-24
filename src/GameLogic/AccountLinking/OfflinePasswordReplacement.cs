// <copyright file="OfflinePasswordReplacement.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.AccountLinking;

using System.Security.Cryptography;
using System.Threading.Tasks;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;

/// <summary>
/// Replaces the password of an account while nobody is logged in with it.
/// </summary>
public static class OfflinePasswordReplacement
{
    /// <summary>
    /// Replaces the password of an account, if nobody is logged in with it.
    /// </summary>
    /// <param name="context">The persistence context.</param>
    /// <param name="loginServer">The login server.</param>
    /// <param name="accountId">The identifier of the account.</param>
    /// <param name="loginName">The login name of the account.</param>
    /// <param name="password">The new password.</param>
    /// <returns>
    /// <c>true</c>, if the password was replaced; <c>false</c>, if the account doesn't exist anymore;
    /// <c>null</c>, if the account is logged in, or it's changed by an administrator at the moment.
    /// </returns>
    public static async ValueTask<bool?> TryReplaceAsync(IPlayerContext context, ILoginServer loginServer, Guid accountId, string loginName, string password)
    {
        // Nobody can log in while the password is replaced; the game server of a logged in player holds the old one.
        var reservationId = RandomNumberGenerator.GetInt32(byte.MaxValue + 1, int.MaxValue);
        if (!await loginServer.TryReserveAccountAsync(loginName, reservationId).ConfigureAwait(false))
        {
            return null;
        }

        try
        {
            return await context.TryReplacePasswordHashAsync(accountId, BCrypt.Net.BCrypt.HashPassword(password)).ConfigureAwait(false);
        }
        finally
        {
            await loginServer.ReleaseAccountReservationAsync(loginName, reservationId).ConfigureAwait(false);
        }
    }
}
