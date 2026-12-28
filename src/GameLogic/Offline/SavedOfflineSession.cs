// <copyright file="SavedOfflineSession.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Offline;

/// <summary>
/// An offline session which is saved, so that it goes on after a restart of the server.
/// </summary>
/// <param name="LoginName">The login name of the account.</param>
/// <param name="CharacterName">The name of the character.</param>
/// <param name="ClientIpAddress">The IP address of the client which started the session, see <see cref="OfflinePlayer.ClientIpAddress"/>.</param>
/// <param name="StartedAtUtc">The time when the player left.</param>
/// <param name="MapNumber">The number of the map of the hunting ground, or <c>null</c> for a session which doesn't hunt.</param>
/// <param name="OriginX">The x-coordinate of the hunting ground, see <see cref="OfflinePlayer.HuntingOrigin"/>.</param>
/// <param name="OriginY">The y-coordinate of the hunting ground.</param>
internal sealed record SavedOfflineSession(string LoginName, string CharacterName, string? ClientIpAddress, DateTime StartedAtUtc, short? MapNumber = null, byte OriginX = 0, byte OriginY = 0);
