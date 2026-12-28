// <copyright file="GlobalMarketViewPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer.RemoteView.GlobalMarket;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.GlobalMarket;
using MUnique.OpenMU.GameLogic.Views.GlobalMarket;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Network;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Shows the global market in the open source client.
/// </summary>
[PlugIn]
[Display(Name = "Global market window", Description = "Sends the items of the global market to the open source client, which shows them in a window.")]
[Guid("5B1A8E37-0C64-4F0B-9E5D-3F27C1B6A904")]
[MinimumClient(106, 3, ClientLanguage.Invariant)]
public class GlobalMarketViewPlugIn : IGlobalMarketViewPlugIn
{
    private const byte StateOnSale = 0;
    private const byte StateOwn = 1;
    private const byte StateSold = 2;

    private readonly RemotePlayer _player;

    /// <summary>
    /// Initializes a new instance of the <see cref="GlobalMarketViewPlugIn"/> class.
    /// </summary>
    /// <param name="player">The player.</param>
    public GlobalMarketViewPlugIn(RemotePlayer player) => this._player = player;

    /// <inheritdoc/>
    public async ValueTask ShowPageAsync(MarketWindowPage page)
    {
        if (this._player.Connection is not { } connection)
        {
            return;
        }

        int Write()
        {
            var size = MarketListRef.GetRequiredSize(page.Listings.Count);
            var span = connection.Output.GetSpan(size)[..size];
            var packet = new MarketListRef(span)
            {
                IsOpen = page.Configuration is not null,
                Page = ToUInt16(page.Number),
                PageCount = ToUInt16(page.Count),
                MaximumAmount = ToUInt16(page.Configuration?.MaximumAmount ?? 0),
                MaximumListings = (byte)Math.Clamp(page.Configuration?.MaximumListings ?? 0, byte.MinValue, byte.MaxValue),
                AllCount = ToUInt16(page.ItemsPerCategory[(int)MarketItemCategory.All]),
                WeaponsCount = ToUInt16(page.ItemsPerCategory[(int)MarketItemCategory.Weapons]),
                ShieldsCount = ToUInt16(page.ItemsPerCategory[(int)MarketItemCategory.Shields]),
                ArmorCount = ToUInt16(page.ItemsPerCategory[(int)MarketItemCategory.Armor]),
                WingsCount = ToUInt16(page.ItemsPerCategory[(int)MarketItemCategory.Wings]),
                OthersCount = ToUInt16(page.ItemsPerCategory[(int)MarketItemCategory.Others]),
                ListingCount = (byte)page.Listings.Count,
            };

            for (var i = 0; i < page.Listings.Count; i++)
            {
                this.WriteListing(packet[i], page.Listings[i]);
            }

            return size;
        }

        await connection.SendAsync(Write).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask ShowOwnListingsAsync(IReadOnlyList<MarketWindowListing> listings)
    {
        if (this._player.Connection is not { } connection)
        {
            return;
        }

        var shown = listings.Take(byte.MaxValue).ToList();
        int Write()
        {
            var size = MarketOwnListingsRef.GetRequiredSize(shown.Count);
            var span = connection.Output.GetSpan(size)[..size];
            var packet = new MarketOwnListingsRef(span) { ListingCount = (byte)shown.Count };
            for (var i = 0; i < shown.Count; i++)
            {
                this.WriteListing(packet[i], shown[i]);
            }

            return size;
        }

        await connection.SendAsync(Write).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask ShowSellableItemsAsync(IReadOnlyList<MarketTraderItem> items)
    {
        if (this._player.Connection is not { } connection)
        {
            return;
        }

        var shown = items.Take(byte.MaxValue).ToList();
        int Write()
        {
            var size = MarketSellableItemsRef.GetRequiredSize(shown.Count);
            var span = connection.Output.GetSpan(size)[..size];
            var packet = new MarketSellableItemsRef(span) { ItemCount = (byte)shown.Count };
            for (var i = 0; i < shown.Count; i++)
            {
                var block = packet[i];
                block.Slot = shown[i].Slot;
                shown[i].Id.TryWriteBytes(block.Id);
                Convert.FromHexString(shown[i].Version).CopyTo(block.Version);
            }

            return size;
        }

        await connection.SendAsync(Write).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask ShowResultAsync(MarketAction action, MarketActionResult result)
    {
        if (this._player.Connection is { } connection)
        {
            await connection.SendMarketActionResponseAsync((MarketActionResponse.MarketAction)action, (MarketActionResponse.MarketResult)result).ConfigureAwait(false);
        }
    }

    private static ushort ToUInt16(int number) => (ushort)Math.Clamp(number, ushort.MinValue, ushort.MaxValue);

    private void WriteListing(MarketListingRef target, MarketWindowListing listing)
    {
        listing.Id.TryWriteBytes(target.Id);
        target.State = listing.IsSold ? StateSold : listing.IsOwn ? StateOwn : StateOnSale;
        target.CharacterName = listing.CharacterName;
        var amounts = listing.Price.Parts.ToDictionary(part => part.Currency, part => ToUInt16(part.Amount));
        target.Bless = GetAmount(0);
        target.Soul = GetAmount(1);
        target.Life = GetAmount(2);
        target.Chaos = GetAmount(3);
        target.SilverMedal = GetAmount(4);
        target.Kundun1 = GetAmount(5);
        target.Kundun2 = GetAmount(6);
        target.Kundun3 = GetAmount(7);
        target.Kundun4 = GetAmount(8);
        target.Kundun5 = GetAmount(9);

        var itemData = target.ItemData;
        itemData.Clear();
        target.ItemDataLength = (byte)this._player.ItemSerializer.SerializeItem(itemData, listing.Item);

        ushort GetAmount(int currency) => amounts.GetValueOrDefault(MarketCurrency.All[currency]);
    }
}
