// <copyright file="MarketTakeRequestHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.MessageHandler.GlobalMarket;

using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.GlobalMarket;
using MUnique.OpenMU.Network.Packets.ClientToServer;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Packet handler which takes an own item off sale or collects a payment (FD 04).
/// </summary>
[PlugIn]
[Display(Name = "Global market: take request", Description = "Takes an own item off sale or collects a payment.")]
[Guid("6E58A1FB-9C30-4D74-B5E2-1F8D07C36A92")]
[BelongsToGroup(GlobalMarketGroupHandlerPlugIn.GroupKey)]
[MinimumClient(106, 3, ClientLanguage.Invariant)]
internal class MarketTakeRequestHandlerPlugIn : ISubPacketHandlerPlugIn
{
    /// <inheritdoc/>
    public bool IsEncryptionExpected => false;

    /// <inheritdoc/>
    public byte Key => MarketTakeRequest.SubCode;

    /// <inheritdoc/>
    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length < MarketTakeRequest.Length)
        {
            player.Logger.LogWarning("Ignoring truncated MarketTakeRequest packet of length {Length}.", packet.Length);
            return;
        }

        await GlobalMarketWindow.TakeAsync(player, new Guid(((MarketTakeRequest)packet).ListingId)).ConfigureAwait(false);
    }
}
