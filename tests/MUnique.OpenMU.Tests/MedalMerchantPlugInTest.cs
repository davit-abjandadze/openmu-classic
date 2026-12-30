// <copyright file="MedalMerchantPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.MiniGames.Medals;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Views.Inventory;

/// <summary>
/// Tests the <see cref="MedalMerchantPlugIn"/> together with the <see cref="BuyNpcItemAction"/>.
/// </summary>
[TestFixture]
public class MedalMerchantPlugInTest
{
    /// <summary>
    /// The slot of the Box of Kundun +4, which is the second item of the default configuration, after the +5.
    /// </summary>
    private const byte StoreSlot = 1;

    private const byte BoxOfKundun4Level = 11;

    private const int BoxOfKundun4Price = 10;

    private const long Money = 1_000;

    /// <summary>
    /// The level of the Box of Luck which is the Gold Medal item of the original game. It doesn't pay at the merchant.
    /// </summary>
    private const byte GoldMedalItemLevel = 6;

    private MedalMerchantPlugIn _plugIn = null!;

    /// <summary>
    /// Tests that the merchant sells only the Box of Kundun +5 for 15, the +4 for 10 and the +3 for 5 silver medals,
    /// and the Magic Backpack for 30 silver medals.
    /// </summary>
    [Test]
    public void DefaultPricesOfBoxesOfKundun()
    {
        var allPrices = MedalMerchantConfiguration.CreateDefault().Prices;
        var backpack = allPrices.Single(p => p.ItemGroup == ItemConstants.MagicBackpack.Group && p.ItemNumber == ItemConstants.MagicBackpack.Number);
        Assert.That(backpack.SilverMedals, Is.EqualTo(30));
        var prices = allPrices.Where(p => p != backpack).ToList();

        Assert.That(prices.Select(p => (int)p.ItemLevel), Is.EqualTo(new[] { 12, 11, 10 }));
        Assert.That(prices.Select(p => p.SilverMedals), Is.EqualTo(new[] { 15, 10, 5 }));
        Assert.That(prices.All(p => p.ItemGroup == MedalItems.Group && p.ItemNumber == MedalItems.Number), Is.True);
    }

    /// <summary>
    /// Tests that a box is bought for silver medals, without paying zen.
    /// </summary>
    [Test]
    public async ValueTask BoxIsBoughtForSilverMedalsAsync()
    {
        var player = await CreatePlayerAsync(silverMedals: 20).ConfigureAwait(false);

        await new BuyNpcItemAction().BuyItemAsync(player, StoreSlot).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items.Select(i => (int)i.Level), Is.EqualTo(new[] { (int)BoxOfKundun4Level }));
        Assert.That(player.Attributes![MedalStats.SilverMedals], Is.EqualTo(20 - BoxOfKundun4Price));
        Assert.That(player.Money, Is.EqualTo(Money));
    }

    /// <summary>
    /// Tests that the purchase is refused without enough silver medals.
    /// </summary>
    [Test]
    public async ValueTask PurchaseWithoutEnoughSilverMedalsIsRefusedAsync()
    {
        var player = await CreatePlayerAsync(silverMedals: BoxOfKundun4Price - 1).ConfigureAwait(false);

        await new BuyNpcItemAction().BuyItemAsync(player, StoreSlot).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items, Is.Empty);
        Assert.That(player.Attributes![MedalStats.SilverMedals], Is.EqualTo(BoxOfKundun4Price - 1));
        Assert.That(player.Money, Is.EqualTo(Money));
        Mock.Get(player.ViewPlugIns.GetPlugIn<IBuyNpcItemFailedPlugIn>()!).Verify(p => p.BuyNpcItemFailedAsync(), Times.Once);
    }

    /// <summary>
    /// Tests that the medal items stay in the inventory when they and the deposited medals aren't enough for the purchase.
    /// </summary>
    [Test]
    public async ValueTask MedalItemsStayWhenNotEnoughAsync()
    {
        var player = await CreatePlayerAsync(silverMedals: 5).ConfigureAwait(false);
        await AddMedalItemsAsync(player, MedalItems.SilverMedalLevel, 3).ConfigureAwait(false);
        await AddMedalItemsAsync(player, GoldMedalItemLevel, 1).ConfigureAwait(false);

        await new BuyNpcItemAction().BuyItemAsync(player, StoreSlot).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items.Count(i => i.Level == MedalItems.SilverMedalLevel), Is.EqualTo(3));
        Assert.That(player.Inventory.Items.Count(i => i.Level == GoldMedalItemLevel), Is.EqualTo(1));
        Assert.That(player.Inventory.Items.Any(i => i.Level == BoxOfKundun4Level), Is.False);
        Assert.That(player.Attributes![MedalStats.SilverMedals], Is.EqualTo(5));
    }

    /// <summary>
    /// Tests that the deposited medals pay first, and only the missing silver medal items are removed from the inventory.
    /// </summary>
    [Test]
    public async ValueTask SilverMedalItemsPayTheRestAsync()
    {
        var player = await CreatePlayerAsync(silverMedals: 5).ConfigureAwait(false);
        await AddMedalItemsAsync(player, MedalItems.SilverMedalLevel, 7).ConfigureAwait(false);
        await AddMedalItemsAsync(player, GoldMedalItemLevel, 1).ConfigureAwait(false);

        await new BuyNpcItemAction().BuyItemAsync(player, StoreSlot).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items.Count(i => i.Level == BoxOfKundun4Level), Is.EqualTo(1));
        Assert.That(player.Inventory.Items.Count(i => i.Level == MedalItems.SilverMedalLevel), Is.EqualTo(2));
        Assert.That(player.Inventory.Items.Count(i => i.Level == GoldMedalItemLevel), Is.EqualTo(1));
        Assert.That(player.Attributes![MedalStats.SilverMedals], Is.EqualTo(0));
    }

    /// <summary>
    /// Tests that the merchant takes exactly the price from the stacks: the smaller stack is used up,
    /// the bigger one keeps the rest, and the client is told both.
    /// </summary>
    /// <param name="firstStack">The pieces of the first stack.</param>
    /// <param name="secondStack">The pieces of the second stack.</param>
    /// <param name="expectedStacks">The expected pieces of the remaining stacks.</param>
    [TestCase(25, 0, new[] { 15 })]
    [TestCase(10, 0, new int[0])]
    [TestCase(20, 4, new[] { 14 })]
    [TestCase(4, 20, new[] { 14 })]
    [TestCase(10, 30, new[] { 30 })]
    [TestCase(5, 5, new int[0])]
    [TestCase(255, 255, new[] { 245, 255 })]
    public async ValueTask StacksPayExactlyThePriceAsync(int firstStack, int secondStack, int[] expectedStacks)
    {
        var player = await CreatePlayerAsync(silverMedals: 0).ConfigureAwait(false);
        await AddMedalItemsAsync(player, MedalItems.SilverMedalLevel, secondStack > 0 ? 2 : 1).ConfigureAwait(false);
        var stacks = player.Inventory!.Items.ToList();
        stacks[0].Durability = firstStack;
        stacks[^1].Durability = secondStack > 0 ? secondStack : firstStack;

        await new BuyNpcItemAction().BuyItemAsync(player, StoreSlot).ConfigureAwait(false);

        Assert.That(player.Inventory.Items.Count(i => i.Level == BoxOfKundun4Level), Is.EqualTo(1));
        var remaining = player.Inventory.Items.Where(i => i.Level == MedalItems.SilverMedalLevel).ToList();
        Assert.That(remaining.Select(i => (int)i.Durability), Is.EquivalentTo(expectedStacks));
        Assert.That(MedalItems.CountSilver(player), Is.EqualTo(firstStack + secondStack - BoxOfKundun4Price));
        foreach (var stack in stacks)
        {
            Mock.Get(player.ViewPlugIns.GetPlugIn<IItemRemovedPlugIn>()!).Verify(p => p.RemoveItemAsync(stack.ItemSlot), remaining.Contains(stack) ? Times.Never : Times.Once);
        }
    }

    /// <summary>
    /// Tests that a stack which is too small stays as it is.
    /// </summary>
    [Test]
    public async ValueTask TooSmallStackStaysAsync()
    {
        var player = await CreatePlayerAsync(silverMedals: 0).ConfigureAwait(false);
        await AddMedalItemsAsync(player, MedalItems.SilverMedalLevel, 1).ConfigureAwait(false);
        var stack = player.Inventory!.Items.Single();
        stack.Durability = BoxOfKundun4Price - 1;

        await new BuyNpcItemAction().BuyItemAsync(player, StoreSlot).ConfigureAwait(false);

        Assert.That(player.Inventory.Items.Single(), Is.SameAs(stack));
        Assert.That(stack.Durability, Is.EqualTo(BoxOfKundun4Price - 1));
    }

    /// <summary>
    /// Tests that the merchant offers the configured items instead of the items of its merchant store,
    /// and that an item of its merchant store without a price isn't offered.
    /// </summary>
    [Test]
    public async ValueTask ConfiguredItemsAreOfferedAsync()
    {
        var player = await CreatePlayerAsync(silverMedals: 0, storeItemLevel: 7).ConfigureAwait(false);

        var items = player.GetOfferedItems(player.OpenedNpc!)!;

        Assert.That(items.Select(i => ((int)i.ItemSlot, (int)i.Level)), Is.EqualTo(new[] { (0, 12), (1, 11), (2, 10) }));
    }

    /// <summary>
    /// Tests that an item which is added to the configuration while the server is running is offered and sold
    /// the next time the store is opened, and is placed in the first free slot where it fits.
    /// </summary>
    [Test]
    public async ValueTask AddedItemIsSoldAsync()
    {
        var player = await CreatePlayerAsync(silverMedals: 30).ConfigureAwait(false);
        var sword = CreateDefinition(0, 1, width: 2, height: 3);
        player.GameContext.Configuration.Items.Add(sword);
        var plugIn = this._plugIn;
        var configuration = MedalMerchantConfiguration.CreateDefault();
        configuration.Prices.Add(new MedalMerchantConfiguration.MedalPrice { ItemGroup = 0, ItemNumber = 1, ItemLevel = 9, SilverMedals = 25 });
        _ = player.GetOfferedItems(player.OpenedNpc!);

        plugIn.Configuration = configuration;
        var items = player.GetOfferedItems(player.OpenedNpc!)!;
        await new BuyNpcItemAction().BuyItemAsync(player, 3).ConfigureAwait(false);

        Assert.That(items.Select(i => (int)i.ItemSlot), Is.EqualTo(new[] { 0, 1, 2, 3 }));
        Assert.That(player.Inventory!.Items.Single().Definition, Is.SameAs(sword));
        Assert.That(player.Inventory.Items.Single().Level, Is.EqualTo(9));
        Assert.That(player.Attributes![MedalStats.SilverMedals], Is.EqualTo(5));
        Assert.That(player.Money, Is.EqualTo(Money));
    }

    /// <summary>
    /// Tests that an item whose options aren't allowed by its definition isn't offered.
    /// </summary>
    [Test]
    public async ValueTask ItemWithInvalidOptionsIsNotOfferedAsync()
    {
        var player = await CreatePlayerAsync(silverMedals: 0).ConfigureAwait(false);
        var plugIn = this._plugIn;
        var configuration = MedalMerchantConfiguration.CreateDefault();
        configuration.Prices.Add(new MedalMerchantConfiguration.MedalPrice { ItemGroup = MedalItems.Group, ItemNumber = MedalItems.Number, Luck = true, SilverMedals = 1 });
        plugIn.Configuration = configuration;

        var items = player.GetOfferedItems(player.OpenedNpc!)!;

        Assert.That(items, Has.Count.EqualTo(3));
    }

    /// <summary>
    /// Tests that an empty slot of the merchant can't be bought.
    /// </summary>
    [Test]
    public async ValueTask EmptySlotIsRefusedAsync()
    {
        var player = await CreatePlayerAsync(silverMedals: 100).ConfigureAwait(false);

        await new BuyNpcItemAction().BuyItemAsync(player, 5).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items, Is.Empty);
        Assert.That(player.Attributes![MedalStats.SilverMedals], Is.EqualTo(100));
        Assert.That(player.Money, Is.EqualTo(Money));
    }

    /// <summary>
    /// Tests that the purchases of other merchants are not changed.
    /// </summary>
    [Test]
    public async ValueTask OtherMerchantsAreNotChangedAsync()
    {
        var player = await CreatePlayerAsync(silverMedals: 100, merchantNumber: 230).ConfigureAwait(false);
        var plugIn = new MedalMerchantPlugIn { Configuration = MedalMerchantConfiguration.CreateDefault() };
        var args = new NpcItemPurchaseArgs(player.OpenedNpc!.Definition.MerchantStore!.Items.Single());

        await plugIn.BeforePurchaseAsync(player, player.OpenedNpc, args).ConfigureAwait(false);

        Assert.That((args.Cancel, args.Price), Is.EqualTo((false, (long?)null)));
        Assert.That(player.Attributes![MedalStats.SilverMedals], Is.EqualTo(100));
    }

    /// <summary>
    /// Tests that a silver medal item can't be dropped from the inventory, but a gold medal item can.
    /// </summary>
    [Test]
    public async ValueTask SilverMedalCantBeDroppedAsync()
    {
        var player = await CreatePlayerAsync(silverMedals: 0).ConfigureAwait(false);
        await AddMedalItemsAsync(player, MedalItems.SilverMedalLevel, 1).ConfigureAwait(false);
        await AddMedalItemsAsync(player, GoldMedalItemLevel, 1).ConfigureAwait(false);
        var silver = player.Inventory!.Items.Single(i => i.Level == MedalItems.SilverMedalLevel);
        var gold = player.Inventory.Items.Single(i => i.Level == GoldMedalItemLevel);
        var target = player.Position;
        player.CurrentMap!.Terrain.WalkMap[target.X, target.Y] = true;

        await new DropItemAction().DropItemAsync(player, silver.ItemSlot, target).ConfigureAwait(false);
        await new DropItemAction().DropItemAsync(player, gold.ItemSlot, target).ConfigureAwait(false);

        Assert.That(player.Inventory.Items, Is.EqualTo(new[] { silver }));
        Mock.Get(player.ViewPlugIns.GetPlugIn<IItemDropResultPlugIn>()!).Verify(p => p.ItemDropResultAsync(silver.ItemSlot, false), Times.Once);
    }

    /// <summary>
    /// Tests that the Exchange window offers the items of the merchant for the same prices, and that they're paid
    /// with the deposited medals and the medal items, without a merchant.
    /// </summary>
    [Test]
    public async ValueTask OfferIsBoughtWithoutMerchantAsync()
    {
        var player = await CreatePlayerAsync(silverMedals: 5).ConfigureAwait(false);
        await AddMedalItemsAsync(player, MedalItems.SilverMedalLevel, 1).ConfigureAwait(false);
        var stack = player.Inventory!.Items.Single();
        stack.Durability = 25;
        player.OpenedNpc = null;

        var offers = this._plugIn.GetOffers(player)!;
        var isBought = await this._plugIn.BuyOfferAsync(player, offers.Id, StoreSlot).ConfigureAwait(false);

        Assert.That(offers.Offers.Select(o => ((int)o.Item.Level, o.SilverMedals)), Is.EqualTo(new[] { (12, 15), (11, 10), (10, 5) }));
        Assert.That(isBought, Is.True);
        Assert.That(player.Inventory.Items.Count(i => i.Level == BoxOfKundun4Level), Is.EqualTo(1));
        Assert.That((player.Attributes![MedalStats.SilverMedals], stack.Durability), Is.EqualTo((0f, 20d)));
        Assert.That(MedalMerchantPlugIn.CountSilverMedals(player), Is.EqualTo(20));
        Assert.That(player.Money, Is.EqualTo(Money));
        Assert.That(this._plugIn.GetOffers(player)!.Id, Is.EqualTo(offers.Id));
    }

    /// <summary>
    /// Tests that nothing changes when an offer can't be bought: without enough medals, for an offer which doesn't exist,
    /// for offers which the player didn't see, during a trade and without space in the inventory.
    /// </summary>
    /// <param name="reason">The reason.</param>
    [TestCase("medals")]
    [TestCase("index")]
    [TestCase("offers")]
    [TestCase("trade")]
    [TestCase("space")]
    public async ValueTask RefusedOfferChangesNothingAsync(string reason)
    {
        var player = await CreatePlayerAsync(silverMedals: reason == "medals" ? BoxOfKundun4Price - 1 : 100).ConfigureAwait(false);
        var medals = player.Attributes![MedalStats.SilverMedals];
        var offers = this._plugIn.GetOffers(player)!;
        if (reason == "offers")
        {
            this._plugIn.Configuration = MedalMerchantConfiguration.CreateDefault();
        }
        else if (reason == "trade")
        {
            player.BackupInventory = new BackupItemStorage(player.Inventory!.ItemStorage);
        }
        else if (reason == "space")
        {
            while (player.Inventory!.FreeSlots.Any())
            {
                await AddMedalItemsAsync(player, GoldMedalItemLevel, 1).ConfigureAwait(false);
            }
        }

        var items = player.Inventory!.Items.ToList();
        var isBought = await this._plugIn.BuyOfferAsync(player, offers.Id, reason == "index" ? offers.Offers.Count : StoreSlot).ConfigureAwait(false);

        Assert.That(isBought, Is.False);
        Assert.That(player.Inventory.Items, Is.EqualTo(items));
        Assert.That(player.Attributes[MedalStats.SilverMedals], Is.EqualTo(medals));
    }

    private static async ValueTask AddMedalItemsAsync(Player player, byte level, int count)
    {
        var boxOfLuck = player.OpenedNpc!.Definition.MerchantStore!.Items.Single().Definition!;
        for (var i = 0; i < count; i++)
        {
            var slot = (byte)(InventoryConstants.LastEquippableItemSlotIndex + 1 + player.Inventory!.Items.Count());
            await player.Inventory.AddItemAsync(slot, CreateItem(boxOfLuck, level)).ConfigureAwait(false);
        }
    }

    private static Item CreateItem(ItemDefinition definition, byte level)
    {
        var item = new Mock<Item>();
        item.SetupAllProperties();
        item.Setup(i => i.ItemOptions).Returns(new List<ItemOptionLink>());
        item.Setup(i => i.ItemSetGroups).Returns(new List<ItemOfItemSet>());
        item.Object.Definition = definition;
        item.Object.Level = level;
        item.Object.Durability = 1;
        return item.Object;
    }

    private static ItemDefinition CreateDefinition(byte group, short number, byte width, byte height)
    {
        var definition = new Mock<ItemDefinition>();
        definition.SetupAllProperties();
        definition.Setup(d => d.PossibleItemOptions).Returns(new List<ItemOptionDefinition>());
        definition.Setup(d => d.PossibleItemSetGroups).Returns(new List<ItemSetGroup>());
        definition.Object.Group = group;
        definition.Object.Number = number;
        definition.Object.Width = width;
        definition.Object.Height = height;
        definition.Object.Durability = 1;
        definition.Object.MaximumItemLevel = 15;
        return definition.Object;
    }

    private async ValueTask<Player> CreatePlayerAsync(int silverMedals, short merchantNumber = MedalMerchantConfiguration.DefaultMerchantNumber, byte storeItemLevel = BoxOfKundun4Level)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        foreach (var attribute in MedalStats.All)
        {
            player.Attributes!.TryAddStatAttribute(new StatAttribute(attribute, 0));
        }

        player.Attributes![MedalStats.SilverMedals] = silverMedals;
        player.Money = (int)Money;
        var plugIn = this._plugIn = new MedalMerchantPlugIn { Configuration = MedalMerchantConfiguration.CreateDefault() };
        player.GameContext.PlugInManager.RegisterPlugInAtPlugInPoint<INpcItemPurchasePlugIn>(plugIn);
        player.GameContext.PlugInManager.RegisterPlugInAtPlugInPoint<IMerchantStoreItemsPlugIn>(plugIn);

        var boxOfLuck = CreateDefinition(MedalItems.Group, MedalItems.Number, width: 1, height: 1);
        player.GameContext.Configuration.Items.Add(boxOfLuck);
        var storeItem = CreateItem(boxOfLuck, storeItemLevel);
        storeItem.ItemSlot = StoreSlot;
        var store = new Mock<ItemStorage>();
        store.SetupAllProperties();
        store.Setup(s => s.Items).Returns(new List<Item> { storeItem });
        player.OpenedNpc = new NonPlayerCharacter(null!, new MonsterDefinition { Number = merchantNumber, MerchantStore = store.Object }, null!);
        return player;
    }
}
