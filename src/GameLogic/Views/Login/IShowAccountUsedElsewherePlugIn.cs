// <copyright file="IShowAccountUsedElsewherePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Views.Login;

/// <summary>
/// Interface of a view whose implementation informs the client that its account is played on another device.
/// </summary>
public interface IShowAccountUsedElsewherePlugIn : IViewPlugIn
{
    /// <summary>
    /// Shows that the session of the client ends, because the player logged in on another device.
    /// The logout has to follow, see <see cref="ILogoutPlugIn"/>.
    /// </summary>
    ValueTask ShowSessionReplacedAsync();

    /// <summary>
    /// Shows that the login, which the client sent by itself, is refused, because the account is played on another device.
    /// It takes the place of the login result.
    /// </summary>
    ValueTask ShowLoginRefusedAsync();
}
