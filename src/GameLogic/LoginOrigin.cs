// <copyright file="LoginOrigin.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic;

/// <summary>
/// Tells where a login comes from. Only newer game clients report it.
/// </summary>
/// <param name="IsTypedByPlayer">
/// If set to <c>true</c>, the player entered the login. Otherwise, the client logs in again by itself, because it lost its connection.
/// </param>
/// <param name="ClientId">A random identifier of the running client, which stays the same until it's closed.</param>
public sealed record LoginOrigin(bool IsTypedByPlayer, Guid ClientId);
