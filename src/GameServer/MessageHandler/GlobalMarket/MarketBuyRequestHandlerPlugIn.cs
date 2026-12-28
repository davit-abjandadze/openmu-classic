// <copyright file="MarketBuyRequestHandlerPlugIn.cs" company="MUnique">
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
/// Packet handler which buys an item on the global market (FD 03).
/// </summary>
[PlugIn]
[Display(Name = "Global market: buy request", Description = "Buys an item on the global market.")]
[Guid("0D93C5A8-E417-4B62-8D0F-72A6E1C94B5E")]
[BelongsToGroup(GlobalMarketGroupHandlerPlugIn.GroupKey)]
[MinimumClient(106, 3, ClientLanguage.Invariant)]
internal class MarketBuyRequestHandlerPlugIn : ISubPacketHandlerPlugIn
{
    /// <inheritdoc/>
    public bool IsEncryptionExpected => false;

    /// <inheritdoc/>
    public byte Key => MarketBuyRequest.SubCode;

    /// <inheritdoc/>
    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length < MarketBuyRequest.Length)
        {
            player.Logger.LogWarning("Ignoring truncated MarketBuyRequest packet of length {Length}.", packet.Length);
            return;
        }

        await GlobalMarketWindow.BuyAsync(player, new Guid(((MarketBuyRequest)packet).ListingId)).ConfigureAwait(false);
    }
}
