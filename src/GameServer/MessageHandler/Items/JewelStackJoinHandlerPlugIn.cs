// <copyright file="JewelStackJoinHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.MessageHandler.Items;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.Network.Packets.ClientToServer;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Handler for packets which join all jewels in the inventory to stacks (BB).
/// </summary>
[PlugIn]
[Display(Name = nameof(PlugInResources.JewelStackJoinHandlerPlugIn_Name), Description = nameof(PlugInResources.JewelStackJoinHandlerPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("A84D2F60-3B17-4E59-9C05-D72B6E1FA438")]
[MinimumClient(106, 3, ClientLanguage.Invariant)]
internal class JewelStackJoinHandlerPlugIn : IPacketHandlerPlugIn
{
    private readonly JoinJewelStacksAction _joinAction = new();

    /// <inheritdoc/>
    public bool IsEncryptionExpected => JewelStackJoinRequest.HeaderType >= 0xC3;

    /// <inheritdoc/>
    public byte Key => JewelStackJoinRequest.Code;

    /// <inheritdoc/>
    public ValueTask HandlePacketAsync(Player player, Memory<byte> packet) => this._joinAction.JoinAsync(player);
}
