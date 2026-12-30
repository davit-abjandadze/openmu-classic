// <copyright file="ItemExchangeRequestHandlerPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.MessageHandler.GlobalMarket;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.ItemExchange;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameServer.RemoteView;
using MUnique.OpenMU.Network;
using MUnique.OpenMU.Network.Packets.ClientToServer;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.PlugIns;

/// <summary>Handles the separate Exchange window on the extended client packet channel.</summary>
[PlugIn]
[Display(Name = "Item exchange window", Description = "Validates a player's manual exchange selection.")]
[Guid("C28A93F3-2D61-4EF2-A877-65647760B293")]
[BelongsToGroup(GlobalMarketGroupHandlerPlugIn.GroupKey)]
[MinimumClient(106, 3, ClientLanguage.Invariant)]
internal class ItemExchangeRequestHandlerPlugIn : ISubPacketHandlerPlugIn
{
    /// <inheritdoc/>
    public bool IsEncryptionExpected => false;

    /// <inheritdoc/>
    public byte Key => ItemExchangeRequest.SubCode;

    /// <inheritdoc/>
    public async ValueTask HandlePacketAsync(Player player, Memory<byte> packet)
    {
        if (packet.Length != ItemExchangeRequest.Length || player is not RemotePlayer remote
            || player.SelectedCharacter is null || player.Inventory is null)
        {
            return;
        }

        ItemExchangeRequest request = packet;
        if (player.PlayerState.CurrentState != PlayerState.EnteredWorld
            || player.GameContext.PlugInManager.GetStrategy<IChatCommandPlugIn>("/exchange") is not ItemExchangeChatCommandPlugIn exchange
            || (exchange.Configuration ??= new ItemExchangeConfiguration()).RequiredItems != request.Slots.Length
            || player.BackupInventory is not null)
        {
            await SendAsync(remote, null, 3).ConfigureAwait(false);
            return;
        }

        var token = new Guid(request.Snapshot);
        byte result = 0;
        Item? received = null;
        if (token != Guid.Empty)
        {
            received = await exchange.ConfirmAsync(player, token, request.TargetIndex, request.Slots.ToArray()).ConfigureAwait(false);
            result = received is null ? (byte)2 : (byte)1;
        }

        await SendAsync(remote, exchange.Open(player), result, received?.ItemSlot ?? 0).ConfigureAwait(false);
    }

    /// <summary>Writes one inventory view in target order followed by inventory slots.</summary>
    /// <param name="player">The recipient.</param>
    /// <param name="snapshot">The current selection or null if unavailable.</param>
    /// <param name="result">The exchange result code.</param>
    /// <param name="receivedSlot">The inventory slot of the item which the player received, or 0.</param>
    /// <returns>The asynchronous send operation.</returns>
    internal static async ValueTask SendAsync(RemotePlayer player, ExchangeSnapshot? snapshot, byte result, byte receivedSlot = 0)
    {
        if (player.Connection is not { } connection)
        {
            return;
        }

        if (snapshot is not null && ItemExchangeListRef.GetRequiredSize(snapshot.Targets.Count + snapshot.Inputs.Count) > ushort.MaxValue)
        {
            snapshot = null;
            result = 3;
        }

        int Write()
        {
            var count = snapshot is null ? 0 : snapshot.Targets.Count + snapshot.Inputs.Count;
            var size = ItemExchangeListRef.GetRequiredSize(count);
            var data = connection.Output.GetSpan(size)[..size];
            data.Clear();
            var packet = new ItemExchangeListRef(data) { Result = result, EntryCount = (ushort)count, ReceivedSlot = receivedSlot };
            if (snapshot is null)
            {
                return size;
            }

            var settings = snapshot.Configuration;
            snapshot.Token.TryWriteBytes(packet.Snapshot);
            packet.TwoOptions = (byte)settings.TwoOptionsChance;
            packet.ThreeOptions = (byte)settings.ThreeOptionsChance;
            packet.Luck = (byte)settings.LuckChance;
            packet.MaxOption = (byte)(settings.MaximumOptionLevel * 4);
            var index = 0;
            foreach (var definition in snapshot.Targets)
            {
                var tier = settings.FindTier(definition.Name.ValueInNeutralLanguage!)!;
                var row = packet[index++];
                row.MinimumDropLevel = (byte)tier.MinimumDropLevel;
                row.MaximumDropLevel = (byte)tier.MaximumDropLevel;
                row.BoxOfKundunLevel = (byte)tier.BoxOfKundunLevel;
                row.IsWeapon = ItemExchangeConfiguration.IsWeapon(definition);
                row.ItemDataLength = (byte)player.ItemSerializer.SerializeItem(row.ItemData, new TemporaryItem { Definition = definition });
            }

            foreach (var (slot, item) in snapshot.Inputs)
            {
                var row = packet[index++];
                row.Slot = slot;
                row.DropLevel = (byte)item.Definition!.DropLevel;
                row.BoxOfKundunLevel = (byte)settings.GetBoxOfKundunLevel(item.Definition);
                row.IsWeapon = ItemExchangeConfiguration.IsWeapon(item.Definition);
                row.ItemDataLength = (byte)player.ItemSerializer.SerializeItem(row.ItemData, item);
            }

            return size;
        }

        await connection.SendAsync(Write).ConfigureAwait(false);
    }
}
