// <copyright file="GlobalMarketRemoteViewTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.GlobalMarket;
using MUnique.OpenMU.GameLogic.ItemExchange;
using MUnique.OpenMU.GameLogic.MiniGames.Medals;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.GameServer.MessageHandler.GlobalMarket;
using MUnique.OpenMU.GameServer.RemoteView;
using MUnique.OpenMU.GameServer.RemoteView.GlobalMarket;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using MUnique.OpenMU.Network.PlugIns;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests the messages of the global market window to the open source client.
/// </summary>
[TestFixture]
public class GlobalMarketRemoteViewTest
{
    private static readonly ClientVersion OpenSourceClient = new(106, 3, ClientLanguage.English);

    private static readonly Guid Id = new("00112233-4455-6677-8899-aabbccddeeff");

    /// <summary>
    /// A page has its numbers and the items with their sellers, prices and data.
    /// </summary>
    [Test]
    public async Task PageAsync()
    {
        var (player, output) = CreatePlayer();
        var item = new TemporaryItem { Definition = new Persistence.BasicModel.ItemDefinition { Group = 0, Number = 3, Durability = 30 }, Level = 7, Durability = 30 };
        var listing = new MarketWindowListing(Id, true, false, "Merchant", MarketPrice.TryParse("14-13-0:3;14-11-12:255")!, item);

        await new GlobalMarketViewPlugIn(player).ShowPageAsync(new MarketWindowPage(new GlobalMarketConfiguration(), 1, 2, [9, 1, 2, 3, 0, 3], [listing])).ConfigureAwait(false);

        var data = output.ToArray();
        Assert.That(data, Has.Length.EqualTo(MarketListRef.GetRequiredSize(1)));
        Assert.That(data.Take(5), Is.EqualTo(new byte[] { 0xC2, 0, (byte)data.Length, 0xFD, 0 }));
        CheckPage(data, listing);

        static void CheckPage(byte[] data, MarketWindowListing listing)
        {
            var packet = (MarketListRef)data.AsSpan();
            Assert.That((packet.IsOpen, packet.Page, packet.PageCount, packet.MaximumAmount, packet.MaximumListings), Is.EqualTo((true, (ushort)1, (ushort)2, (ushort)255, (byte)10)));
            Assert.That((packet.AllCount, packet.WeaponsCount, packet.ShieldsCount, packet.ArmorCount, packet.WingsCount, packet.OthersCount), Is.EqualTo(((ushort)9, (ushort)1, (ushort)2, (ushort)3, (ushort)0, (ushort)3)));
            var entry = packet[0];
            Assert.That(new Guid(entry.Id), Is.EqualTo(listing.Id));
            Assert.That((entry.State, entry.CharacterName), Is.EqualTo(((byte)1, "Merchant")));
            Assert.That((entry.Bless, entry.Soul, entry.SilverMedal, entry.Kundun5), Is.EqualTo(((ushort)3, (ushort)0, (ushort)0, (ushort)255)));

            Span<byte> expected = stackalloc byte[15];
            var length = new ItemSerializerExtended().SerializeItem(expected, listing.Item);
            Assert.That(entry.ItemDataLength, Is.EqualTo(length));
            Assert.That(entry.ItemData[..length].ToArray(), Is.EqualTo(expected[..length].ToArray()));
        }
    }

    /// <summary>
    /// A closed market is an empty page.
    /// </summary>
    [Test]
    public async Task ClosedMarketAsync()
    {
        var (player, output) = CreatePlayer();

        await new GlobalMarketViewPlugIn(player).ShowPageAsync(new MarketWindowPage(null, 0, 0, new int[6], [])).ConfigureAwait(false);

        Assert.That(output.ToArray(), Is.EqualTo(new byte[] { 0xC2, 0, 26, 0xFD }.Concat(new byte[22])));
    }

    /// <summary>
    /// The seller gets the items which can be sold, with their slots and versions, and the results.
    /// </summary>
    [Test]
    public async Task SellableItemsAndResultAsync()
    {
        var (player, output) = CreatePlayer();
        var view = new GlobalMarketViewPlugIn(player);

        await view.ShowSellableItemsAsync([new MarketTraderItem(Id, 13, "0123456789ABCDEF", "{}")]).ConfigureAwait(false);
        await view.ShowResultAsync(MarketAction.Buy, MarketActionResult.InventoryFull).ConfigureAwait(false);

        byte[] sellable = [0xC2, 0, 31, 0xFD, 2, 1, 13, .. Id.ToByteArray(), 0x01, 0x23, 0x45, 0x67, 0x89, 0xAB, 0xCD, 0xEF];
        Assert.That(output.ToArray(), Is.EqualTo(sellable.Concat(new byte[] { 0xC1, 6, 0xFD, 3, 1, 11 })));
    }

    /// <summary>
    /// Every result of the game has the same number in the message.
    /// </summary>
    [Test]
    public void ResultsAreTheSame()
    {
        Assert.That(Enum.GetValues<MarketActionResponse.MarketResult>().Select(value => value.ToString()), Is.EqualTo(Enum.GetNames<MarketActionResult>()));
        Assert.That(Enum.GetValues<MarketActionResponse.MarketAction>().Select(value => value.ToString()), Is.EqualTo(Enum.GetNames<MarketAction>()));
    }

    /// <summary>Exchange uses a long packet, including when the target list exceeds 255 bytes.</summary>
    [Test]
    public async Task ItemExchangeListAsync()
    {
        var (player, output) = CreatePlayer();
        var owner = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var settings = new ItemExchangeConfiguration();
        foreach (var name in settings.Tiers.Last().TargetItems.Take(16))
        {
            owner.GameContext.Configuration.Items.Add(new Persistence.BasicModel.ItemDefinition { Name = name, IsActive = true, Group = 8, Number = 1 });
        }

        var snapshot = new ItemExchangeChatCommandPlugIn { Configuration = settings }.Open(owner);
        await ItemExchangeRequestHandlerPlugIn.SendAsync(player, snapshot, 1, 23).ConfigureAwait(false);
        var bytes = output.ToArray();
        Assert.That(bytes.Take(5), Is.EqualTo(new byte[] { 0xC2, 1, 125, 0xFD, 0x20 }));
        Assert.That(bytes, Has.Length.EqualTo(381));
        Assert.That(new Guid(bytes.AsSpan(5, 16)), Is.EqualTo(snapshot.Token));
        Assert.That(bytes.Skip(21).Take(14), Is.EqualTo(new byte[] { 1, 25, 5, 50, 12, 16, 0, 23, 0, 0, 0, 0, 5, 0 }));
        Assert.That(bytes[35], Is.InRange(5, 15));
    }

    /// <summary>The silver medal page of the Exchange window gets the prices as numbers of four bytes.</summary>
    /// <param name="isAvailable">Whether the medal merchant is active.</param>
    [Test]
    public async Task SilverExchangeListAsync([Values] bool isAvailable)
    {
        var (player, output) = CreatePlayer();
        var definition = new Persistence.BasicModel.ItemDefinition { Group = 14, Number = 11, Durability = 1 };
        var offers = new MedalOffers(Guid.NewGuid(), [new MedalOffer(new TemporaryItem { Definition = definition, Level = 12, Durability = 1 }, 15), new MedalOffer(new TemporaryItem { Definition = definition, Level = 11, Durability = 1 }, 300)]);

        await SilverExchangeRequestHandlerPlugIn.SendAsync(player, isAvailable ? offers : null, 1).ConfigureAwait(false);

        var bytes = output.ToArray();
        Assert.That(bytes, Has.Length.EqualTo(isAvailable ? 67 : 27));
        Assert.That(bytes.Take(5), Is.EqualTo(new byte[] { 0xC2, 0, (byte)bytes.Length, 0xFD, 0x21 }));
        Assert.That(new Guid(bytes.AsSpan(5, 16)), Is.EqualTo(isAvailable ? offers.Id : Guid.Empty));
        Assert.That(bytes.Skip(21).Take(6), Is.EqualTo(new byte[] { (byte)(isAvailable ? 1 : 3), 0, 0, 0, 0, (byte)(isAvailable ? 2 : 0) }));
        if (isAvailable)
        {
            Assert.That(bytes.Skip(27).Take(4), Is.EqualTo(new byte[] { 15, 0, 0, 0 }));
            Assert.That(bytes.Skip(47).Take(4), Is.EqualTo(new byte[] { 44, 1, 0, 0 }));
            Assert.That(bytes[31], Is.InRange(5, 15));
        }
    }

    private static (RemotePlayer Player, MemoryStream Output) CreatePlayer()
    {
        var manager = new PlugInManager(null, new NullLoggerFactory(), null, null);
        manager.RegisterPlugIn<IItemSerializer, ItemSerializerExtended>();
        var gameContext = new Mock<IGameServerContext>();
        gameContext.Setup(c => c.PersistenceContextProvider).Returns(new Mock<IPersistenceContextProvider>().Object);
        gameContext.Setup(c => c.Configuration).Returns(new GameConfiguration());
        gameContext.Setup(c => c.PlugInManager).Returns(manager);
        gameContext.Setup(c => c.FeaturePlugIns).Returns(new FeaturePlugInContainer(manager));
        gameContext.Setup(c => c.LoggerFactory).Returns(new NullLoggerFactory());
        return CastleSiegeRemoteViewTestHelper.CreatePlayer(gameContext.Object, OpenSourceClient);
    }
}
