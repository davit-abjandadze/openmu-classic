// <copyright file="MarketSellRequestHandlerPlugIn.cs" company="MUnique">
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
/// Packet handler which puts an item on the global market (FD 02).
/// </summary>
[PlugIn]
[Display(Name = "Global market: sell request", Description = "Puts an item on the global market.")]
[Guid("F62B9E04-1D7A-4853-A0C6-D38E5B7F1429")]
[BelongsToGroup(GlobalMarketGroupHandlerPlugIn.GroupKey)]
[MinimumClient(106, 3, ClientLanguage.Invariant)]
internal class MarketSellRequestHandlerPlugIn : ISubPacketHandlerPlugIn
{
    /// <summary>
    /// The first versions of the window in the game client don't know the last field, the number of pieces.
    /// </summary>
    private static readonly int LengthWithoutPieces = MarketSellRequest.Length - sizeof(byte);

    /// <inheritdoc/>
    public bool IsEncryptionExpected => false;

    /// <inheritdoc/>
    public byte Key => MarketSellRequest.SubCode;

    /// <inheritdoc/>
    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length < LengthWithoutPieces)
        {
            player.Logger.LogWarning("Ignoring truncated MarketSellRequest packet of length {Length}.", packet.Length);
            return;
        }

        var (itemId, itemVersion, price) = Read(packet);
        int? pieces = packet.Length < MarketSellRequest.Length ? null : ((MarketSellRequest)packet).Pieces;
        await GlobalMarketWindow.SellAsync(player, itemId, itemVersion, price, pieces > 0 ? pieces : null).ConfigureAwait(false);
    }

    private static (Guid ItemId, string ItemVersion, IReadOnlyDictionary<string, int> Price) Read(MarketSellRequest message)
    {
        int[] amounts = [message.Bless, message.Soul, message.Life, message.Chaos, message.SilverMedal, message.Kundun1, message.Kundun2, message.Kundun3, message.Kundun4, message.Kundun5];
        var price = MarketCurrency.All.Zip(amounts)
            .Where(part => part.Second > 0)
            .ToDictionary(part => part.First.Key, part => part.Second);
        return (new Guid(message.ItemId), Convert.ToHexString(message.ItemVersion), price);
    }
}
