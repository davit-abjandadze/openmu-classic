// <copyright file="LoginOriginHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.MessageHandler.Login;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.PlugIns;
using LoginOriginPacket = MUnique.OpenMU.Network.Packets.ClientToServer.LoginOrigin;

/// <summary>
/// Handles the packet which tells where the following login comes from.
/// </summary>
[PlugIn]
[Display(Name = "Login origin", Description = "Remembers whether the player typed the login, or whether the client logs in again by itself.")]
[Guid("B1D0E6E4-52C7-4F0B-9E0C-6E2B7C3F8A15")]
[BelongsToGroup(LogInOutGroup.GroupKey)]
internal class LoginOriginHandlerPlugIn : ISubPacketHandlerPlugIn
{
    /// <inheritdoc/>
    public bool IsEncryptionExpected => false;

    /// <inheritdoc/>
    public byte Key => LoginOriginPacket.SubCode;

    /// <inheritdoc/>
    public ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        // It belongs to the next login. The origin of the running session must not change afterwards.
        if (packet.Length == LoginOriginPacket.Length && player.PlayerState.CurrentState == PlayerState.LoginScreen)
        {
            LoginOriginPacket message = packet;
            player.LoginOrigin = new LoginOrigin(message.IsTypedByPlayer, new Guid(message.ClientId));
        }

        return ValueTask.CompletedTask;
    }
}
