// <copyright file="ItemStackTradeTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.MiniGames.Medals;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.GameLogic.PlayerActions.Trade;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Tests that a cancelled trade or crafting never changes the number of pieces in the stacks of a player.
/// </summary>
[TestFixture]
public class ItemStackTradeTest
{
    private const byte FirstSlot = 20;
    private const byte SecondSlot = 21;

    /// <summary>
    /// Stacks are not merged during a trade, because the cancellation brings back the items as they were in the beginning.
    /// </summary>
    /// <param name="firstPieces">The pieces of the stack which is moved.</param>
    /// <param name="secondPieces">The pieces of the stack on which it's moved.</param>
    [TestCase(100, 100)]
    [TestCase(200, 100)]
    public async ValueTask PiecesStayTheSameWhenTradeIsCancelledAsync(int firstPieces, int secondPieces)
    {
        var (player, first, second) = await CreatePlayerInTradeAsync(firstPieces, secondPieces).ConfigureAwait(false);

        await new MoveItemAction().MoveItemAsync(player, FirstSlot, Storages.Inventory, SecondSlot, Storages.Inventory).ConfigureAwait(false);
        await new TradeCancelAction().CancelTradeAsync(player).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items, Is.EquivalentTo(new[] { first, second }));
        Assert.That(player.Inventory.Items.Sum(item => item.Durability), Is.EqualTo(firstPieces + secondPieces));
    }

    /// <summary>
    /// Without a trade, the stacks are merged as usual.
    /// </summary>
    [Test]
    public async ValueTask StacksAreMergedAfterTradeAsync()
    {
        var (player, _, second) = await CreatePlayerInTradeAsync(100, 100).ConfigureAwait(false);
        await new TradeCancelAction().CancelTradeAsync(player).ConfigureAwait(false);

        await new MoveItemAction().MoveItemAsync(player, FirstSlot, Storages.Inventory, SecondSlot, Storages.Inventory).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items, Is.EquivalentTo(new[] { second }));
        Assert.That(second.Durability, Is.EqualTo(200));
    }

    /// <summary>
    /// An item can't be dropped during a trade; otherwise, the cancellation would bring it back, while it's on the ground.
    /// </summary>
    [Test]
    public async ValueTask StackIsNotDroppedDuringTradeAsync()
    {
        var (player, first, second) = await CreatePlayerInTradeAsync(100, 100).ConfigureAwait(false);
        player.CurrentMap!.Terrain.WalkMap[player.Position.X, player.Position.Y] = true;

        await new DropItemAction().DropItemAsync(player, FirstSlot, player.Position).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items, Is.EquivalentTo(new[] { first, second }));

        await new TradeCancelAction().CancelTradeAsync(player).ConfigureAwait(false);
        await new DropItemAction().DropItemAsync(player, FirstSlot, player.Position).ConfigureAwait(false);

        Assert.That(player.Inventory.Items, Is.EquivalentTo(new[] { second }));
    }

    /// <summary>
    /// Silver Medals which are picked up go onto the stack in the inventory, and a full stack leaves the rest in a new one.
    /// The boxes, which are other levels of the same item, stay separate.
    /// </summary>
    [Test]
    public async ValueTask PickedUpSilverMedalsStackAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var definition = new ItemDefinition { Group = MedalItems.Group, Number = MedalItems.Number, Width = 1, Height = 1, Durability = 1, IsDroppable = true };

        await PickUpAsync(MedalItems.SilverMedalLevel, 1).ConfigureAwait(false);
        await PickUpAsync(MedalItems.SilverMedalLevel, 1).ConfigureAwait(false);
        await PickUpAsync(MedalItems.SilverMedalLevel, 251).ConfigureAwait(false);
        await PickUpAsync(MedalItems.SilverMedalLevel, 6).ConfigureAwait(false);
        await PickUpAsync(11, 1).ConfigureAwait(false);
        await PickUpAsync(11, 1).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items.Where(i => i.IsSilverMedal()).Select(i => i.Durability), Is.EquivalentTo(new[] { 255, 4 }));
        Assert.That(player.Inventory.Items.Where(i => i.Level == 11).Select(i => i.Durability), Is.EqualTo(new[] { 1, 1 }));

        async ValueTask PickUpAsync(byte level, int pieces)
        {
            var item = new TemporaryItem { Definition = definition, Level = level, Durability = pieces };
            var (success, _) = await new DroppedItem(item, player.Position, player.CurrentMap!, null, null).TryPickUpByAsync(player).ConfigureAwait(false);
            Assert.That(success, Is.True);
        }
    }

    /// <summary>
    /// A stack which is moved onto itself stays as it is.
    /// </summary>
    /// <param name="pieces">The pieces of the stack.</param>
    [TestCase(1)]
    [TestCase(100)]
    [TestCase(200)]
    [TestCase(255)]
    public async ValueTask StackMovedOntoItselfStaysAsync(int pieces)
    {
        var (player, first, second) = await CreatePlayerInTradeAsync(pieces, 7).ConfigureAwait(false);
        await new TradeCancelAction().CancelTradeAsync(player).ConfigureAwait(false);

        await new MoveItemAction().MoveItemAsync(player, FirstSlot, Storages.Inventory, FirstSlot, Storages.Inventory).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items, Is.EquivalentTo(new[] { first, second }));
        Assert.That(first.Durability, Is.EqualTo(pieces));
    }

    /// <summary>
    /// Somebody who has a stack of Silver Medals can't take the medals which just dropped for another player.
    /// </summary>
    [Test]
    public async ValueTask StackGivesNoRightToForeignMedalsAsync()
    {
        var owner = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var stranger = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var definition = new ItemDefinition { Group = MedalItems.Group, Number = MedalItems.Number, Width = 1, Height = 1, Durability = 1, IsDroppable = true };
        var stack = stranger.PersistenceContext.CreateNew<Item>();
        stack.Definition = definition;
        stack.Level = MedalItems.SilverMedalLevel;
        stack.Durability = 5;
        await stranger.Inventory!.AddItemAsync(FirstSlot, stack).ConfigureAwait(false);
        stranger.Position = new Point(147, 120);

        await PickUpDropOfAsync(owner).ConfigureAwait(false);
        Assert.That(stack.Durability, Is.EqualTo(5));

        await PickUpDropOfAsync(stranger).ConfigureAwait(false);
        Assert.That(stack.Durability, Is.EqualTo(6));

        async ValueTask PickUpDropOfAsync(Player player)
        {
            var medal = new TemporaryItem { Definition = definition, Level = MedalItems.SilverMedalLevel, Durability = 1 };
            var drop = new DroppedItem(medal, stranger.Position, stranger.CurrentMap!, null, player.GetAsEnumerable());
            await stranger.CurrentMap!.AddAsync(drop).ConfigureAwait(false);
            await new PickupItemAction().PickupItemAsync(stranger, drop.Id).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Nothing is picked up during a trade, because the cancellation brings back the inventory and the zen as they were
    /// in the beginning. It stays on the ground, so that it can be picked up afterwards.
    /// </summary>
    [Test]
    public async ValueTask NothingIsPickedUpDuringTradeAsync()
    {
        var (player, first, second) = await CreatePlayerInTradeAsync(100, 100).ConfigureAwait(false);
        var money = player.Money;
        player.GameContext.Configuration.MaximumInventoryMoney = int.MaxValue;
        var item = new TemporaryItem { Definition = first.Definition, Level = first.Level, Durability = 5 };
        var droppedItem = new DroppedItem(item, player.Position, player.CurrentMap!, null, player.GetAsEnumerable());
        var droppedMoney = new DroppedMoney(1000, player.Position, player.CurrentMap!);
        await player.CurrentMap!.AddAsync(droppedItem).ConfigureAwait(false);
        await player.CurrentMap.AddAsync(droppedMoney).ConfigureAwait(false);

        await PickUpAsync().ConfigureAwait(false);

        Assert.That(first.Durability + second.Durability, Is.EqualTo(200));
        Assert.That(player.Money, Is.EqualTo(money));
        Assert.That(player.CurrentMap.GetDrop(droppedItem.Id), Is.SameAs(droppedItem));
        Assert.That(player.CurrentMap.GetDrop(droppedMoney.Id), Is.SameAs(droppedMoney));

        await new TradeCancelAction().CancelTradeAsync(player).ConfigureAwait(false);
        await PickUpAsync().ConfigureAwait(false);

        Assert.That(player.Inventory!.Items.Sum(i => i.Durability), Is.EqualTo(205));
        Assert.That(player.Money, Is.EqualTo(money + 1000));

        async ValueTask PickUpAsync()
        {
            await new PickupItemAction().PickupItemAsync(player, droppedItem.Id).ConfigureAwait(false);
            await new PickupItemAction().PickupItemAsync(player, droppedMoney.Id).ConfigureAwait(false);
        }
    }

    private static async ValueTask<(Player Player, Item First, Item Second)> CreatePlayerInTradeAsync(int firstPieces, int secondPieces)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var partner = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var definition = new ItemDefinition { Group = 14, Number = 21, Width = 1, Height = 1, Durability = 255, IsDroppable = true };
        var first = await AddStackAsync(FirstSlot, firstPieces).ConfigureAwait(false);
        var second = await AddStackAsync(SecondSlot, secondPieces).ConfigureAwait(false);
        Assert.That(first.IsStackable(), Is.True);

        await new TradeRequestAction().RequestTradeAsync(player, partner).ConfigureAwait(false);
        await new TradeAcceptAction().HandleTradeAcceptAsync(partner, true).ConfigureAwait(false);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.TradeOpened));
        return (player, first, second);

        async ValueTask<Item> AddStackAsync(byte slot, int pieces)
        {
            var item = player.PersistenceContext.CreateNew<Item>();
            item.Definition = definition;
            item.Level = 3;
            item.Durability = pieces;
            Assert.That(await player.Inventory!.AddItemAsync(slot, item).ConfigureAwait(false), Is.True);
            return item;
        }
    }
}
