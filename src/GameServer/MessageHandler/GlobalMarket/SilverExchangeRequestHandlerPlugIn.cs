// <copyright file="SilverExchangeRequestHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.MessageHandler.GlobalMarket;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.MiniGames.Medals;
using MUnique.OpenMU.GameServer.RemoteView;
using MUnique.OpenMU.Network;
using MUnique.OpenMU.Network.Packets.ClientToServer;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Handles the silver medal page of the Exchange window, which sells the items of the <see cref="MedalMerchantPlugIn"/>.
/// </summary>
[PlugIn]
[Display(Name = "Silver exchange window", Description = "Sells the items of the medal merchant for silver medals in the Exchange window.")]
[Guid("5B7E1F0A-94C2-4D36-A5E8-3F61B2D7C904")]
[BelongsToGroup(GlobalMarketGroupHandlerPlugIn.GroupKey)]
[MinimumClient(106, 3, ClientLanguage.Invariant)]
internal class SilverExchangeRequestHandlerPlugIn : ISubPacketHandlerPlugIn
{
    private const byte Ready = 0;
    private const byte Completed = 1;
    private const byte Rejected = 2;
    private const byte Unavailable = 3;

    /// <inheritdoc/>
    public bool IsEncryptionExpected => false;

    /// <inheritdoc/>
    public byte Key => SilverExchangeRequest.SubCode;

    /// <inheritdoc/>
    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length != SilverExchangeRequest.Length || player is not RemotePlayer remote
            || player.SelectedCharacter is null || player.Inventory is null)
        {
            return;
        }

        SilverExchangeRequest request = packet;
        if (player.PlayerState.CurrentState != PlayerState.EnteredWorld
            || player.BackupInventory is not null
            || MedalMerchantPlugIn.GetActive(player.GameContext) is not { } merchant)
        {
            await SendAsync(remote, null, Unavailable).ConfigureAwait(false);
            return;
        }

        var offersId = new Guid(request.Snapshot);
        var result = Ready;
        if (offersId != Guid.Empty)
        {
            result = await merchant.BuyOfferAsync(player, offersId, request.OfferIndex).ConfigureAwait(false) ? Completed : Rejected;
        }

        await SendAsync(remote, merchant.GetOffers(player), result).ConfigureAwait(false);
    }

    /// <summary>
    /// Sends the offers and the silver medals of the player.
    /// </summary>
    /// <param name="player">The recipient.</param>
    /// <param name="offers">The offers, or <c>null</c> if they're unavailable.</param>
    /// <param name="result">The result code.</param>
    /// <returns>The asynchronous send operation.</returns>
    internal static async ValueTask SendAsync(RemotePlayer player, MedalOffers? offers, byte result)
    {
        if (player.Connection is not { } connection)
        {
            return;
        }

        int Write()
        {
            var count = Math.Min(offers?.Offers.Count ?? 0, byte.MaxValue);
            var size = SilverExchangeListRef.GetRequiredSize(count);
            var data = connection.Output.GetSpan(size)[..size];
            data.Clear();
            var packet = new SilverExchangeListRef(data)
            {
                Result = offers is null ? Unavailable : result,
                SilverMedals = (uint)MedalMerchantPlugIn.CountSilverMedals(player),
                OfferCount = (byte)count,
            };
            offers?.Id.TryWriteBytes(packet.Snapshot);
            for (var i = 0; i < count; i++)
            {
                var row = packet[i];
                row.SilverMedals = (uint)offers!.Offers[i].SilverMedals;
                row.ItemDataLength = (byte)player.ItemSerializer.SerializeItem(row.ItemData, offers.Offers[i].Item);
            }

            return size;
        }

        await connection.SendAsync(Write).ConfigureAwait(false);
    }
}
