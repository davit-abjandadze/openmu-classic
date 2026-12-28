// <copyright file="MarketOwnListRequestHandlerPlugIn.cs" company="MUnique">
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
/// Packet handler which shows the own sales and the items which can be sold (FD 01).
/// </summary>
[PlugIn]
[Display(Name = "Global market: own sales request", Description = "Shows the own sales and the items which can be sold.")]
[Guid("A8D40F17-5E2B-4D96-93C8-6B1F7E0A2D35")]
[BelongsToGroup(GlobalMarketGroupHandlerPlugIn.GroupKey)]
[MinimumClient(106, 3, ClientLanguage.Invariant)]
internal class MarketOwnListRequestHandlerPlugIn : ISubPacketHandlerPlugIn
{
    /// <inheritdoc/>
    public bool IsEncryptionExpected => false;

    /// <inheritdoc/>
    public byte Key => MarketOwnListRequest.SubCode;

    /// <inheritdoc/>
    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length < MarketOwnListRequest.Length)
        {
            player.Logger.LogWarning("Ignoring truncated MarketOwnListRequest packet of length {Length}.", packet.Length);
            return;
        }

        await GlobalMarketWindow.ShowOwnAsync(player).ConfigureAwait(false);
    }
}
