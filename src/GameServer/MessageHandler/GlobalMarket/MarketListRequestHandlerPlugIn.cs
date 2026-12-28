// <copyright file="MarketListRequestHandlerPlugIn.cs" company="MUnique">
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
/// Packet handler which shows a page of the items on sale (FD 00).
/// </summary>
[PlugIn]
[Display(Name = "Global market: list request", Description = "Shows a page of the items on sale.")]
[Guid("3C7E1B90-46D8-4A25-B1F3-0E95A2C7D681")]
[BelongsToGroup(GlobalMarketGroupHandlerPlugIn.GroupKey)]
[MinimumClient(106, 3, ClientLanguage.Invariant)]
internal class MarketListRequestHandlerPlugIn : ISubPacketHandlerPlugIn
{
    /// <inheritdoc/>
    public bool IsEncryptionExpected => false;

    /// <inheritdoc/>
    public byte Key => MarketListRequest.SubCode;

    /// <inheritdoc/>
    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length < MarketListRequest.Length)
        {
            player.Logger.LogWarning("Ignoring truncated MarketListRequest packet of length {Length}.", packet.Length);
            return;
        }

        await GlobalMarketWindow.ShowPageAsync(player, CreateFilter(packet), ((MarketListRequest)packet).Page, ((MarketListRequest)packet).PageSize).ConfigureAwait(false);
    }

    private static MarketFilter CreateFilter(MarketListRequest message)
    {
        // An unknown number, e.g. of a newer client, is no filter.
        var category = (MarketItemCategory)message.Category;
        var sortOrder = (MarketSortOrder)message.SortOrder;
        return new MarketFilter(
            Enum.IsDefined(category) ? category : MarketItemCategory.All,
            message.CharacterClass > 0 ? message.CharacterClass - 1 : null,
            MarketCurrency.All.ElementAtOrDefault(message.Currency - 1),
            message.MinimumLevel,
            message.MinimumOptionLevel,
            (MarketOptionFilter)message.Options,
            message.SearchText.Trim(),
            Enum.IsDefined(sortOrder) ? sortOrder : MarketSortOrder.Newest);
    }
}
