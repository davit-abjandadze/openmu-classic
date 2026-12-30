// <copyright file="JewelStackSplitHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.MessageHandler.Items;

using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.Network.Packets.ClientToServer;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Handler for packets which take one jewel off a stack (BE).
/// </summary>
[PlugIn]
[Display(Name = nameof(PlugInResources.JewelStackSplitHandlerPlugIn_Name), Description = nameof(PlugInResources.JewelStackSplitHandlerPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("5C0E7B1A-93D4-4F68-A2C7-1E8D46B0F359")]
[MinimumClient(106, 3, ClientLanguage.Invariant)]
internal class JewelStackSplitHandlerPlugIn : IPacketHandlerPlugIn
{
    private readonly SplitJewelStackAction _splitAction = new();

    /// <inheritdoc/>
    public bool IsEncryptionExpected => JewelStackSplitRequest.HeaderType >= 0xC3;

    /// <inheritdoc/>
    public byte Key => JewelStackSplitRequest.Code;

    /// <inheritdoc/>
    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length < JewelStackSplitRequest.Length)
        {
            player.Logger.LogWarning("Ignoring truncated JewelStackSplitRequest packet of length {Length}.", packet.Length);
            return;
        }

        JewelStackSplitRequest message = packet;
        await this._splitAction.SplitAsync(player, message.ItemSlot).ConfigureAwait(false);
    }
}
