// <copyright file="FarmAccount.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.FarmReturn;

/// <summary>
/// What the server remembers about an account, so that its characters can hunt on without the game client.
/// </summary>
/// <param name="LoginName">The login name of the account.</param>
internal sealed record FarmAccount(string LoginName)
{
    /// <summary>
    /// Gets the number of returns which were used without paying for them.
    /// </summary>
    public int FreeReturnsUsed { get; init; }

    /// <summary>
    /// Gets the identifier of the game server on which the account was last.
    /// </summary>
    public byte ServerId { get; init; }

    /// <summary>
    /// Gets the IP address of the last game client of the account. A session without a client counts for it.
    /// </summary>
    public string? ClientIpAddress { get; init; }

    /// <summary>
    /// Gets the time which the account spent without a game client since it was in the game with one.
    /// </summary>
    /// <remarks>
    /// A return doesn't give new time. Otherwise, the limit of the offline sessions (see
    /// <see cref="MuHelper.MuHelperConfiguration.MaximumOfflineSessionDuration"/>) would mean nothing.
    /// </remarks>
    public TimeSpan OfflineTime { get; init; }
}
