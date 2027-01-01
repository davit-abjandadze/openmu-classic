// <copyright file="JewelStackTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlayerActions.ItemConsumeActions;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.GameLogic.PlayerActions.Trade;
using MUnique.OpenMU.GameLogic.PlayerShopCurrencies;
using MUnique.OpenMU.GameLogic.Views.Inventory;
using MUnique.OpenMU.GameLogic.Views.NPC;
using ItemExtensions = MUnique.OpenMU.DataModel.ItemExtensions;

/// <summary>
/// Tests for the stacks of jewels in the inventory.
/// </summary>
[TestFixture]
public class JewelStackTest
{
    private const byte FirstSlot = 20;
    private const byte SecondSlot = 21;

    private readonly ItemDefinition _bless = new Persistence.BasicModel.ItemDefinition { Name = "Jewel of Bless", Group = 14, Number = 13, Width = 1, Height = 1, Durability = 1, IsDroppable = true };
    private readonly ItemDefinition _medal = new Persistence.BasicModel.ItemDefinition { Name = "Silver Medal", Group = ItemExtensions.SilverMedalGroup, Number = ItemExtensions.SilverMedalNumber, Width = 1, Height = 1, Durability = 1, IsDroppable = true };
    private readonly ItemDefinition _bundle = new Persistence.BasicModel.ItemDefinition { Name = "Bless (bundle)", Group = 12, Number = 30, Width = 1, Height = 1, Durability = 1 };

    /// <summary>
    /// The six jewels are stacked up to 30, and other items with one piece stay as they are.
    /// </summary>
    /// <param name="group">The group of the item.</param>
    /// <param name="number">The number of the item.</param>
    /// <param name="expected">The maximum size of a stack.</param>
    [TestCase(14, 13, 30)]
    [TestCase(14, 14, 30)]
    [TestCase(14, 16, 30)]
    [TestCase(14, 22, 30)]
    [TestCase(14, 31, 30)]
    [TestCase(12, 15, 30)]
    [TestCase(14, 41, 1)]
    [TestCase(12, 30, 1)]
    [TestCase(14, 11, 1)]
    public void StackSize(byte group, short number, int expected)
    {
        var item = new TemporaryItem { Definition = new ItemDefinition { Group = group, Number = number, Width = 1, Height = 1, Durability = 1 }, Durability = 1 };

        Assert.That(item.GetMaximumStackSize(), Is.EqualTo(expected));
        Assert.That(item.IsStackable(), Is.EqualTo(expected > 1));
        Assert.That(item.GetMaximumDurabilityOfOnePiece(), Is.EqualTo(1));
    }

    /// <summary>
    /// A jewel which is moved onto the same jewel joins it, until the stack has 30 of them.
    /// </summary>
    /// <param name="moved">The number of jewels which are moved.</param>
    /// <param name="target">The number of jewels on which they're moved.</param>
    /// <param name="expected">The expected stacks.</param>
    [TestCase(1, 1, new[] { 2 })]
    [TestCase(1, 29, new[] { 30 })]
    [TestCase(20, 15, new[] { 5, 30 })]
    [TestCase(1, 30, new[] { 1, 30 })]
    public async ValueTask MovedJewelsJoinAsync(int moved, int target, int[] expected)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await this.AddAsync(player, FirstSlot, moved).ConfigureAwait(false);
        await this.AddAsync(player, SecondSlot, target).ConfigureAwait(false);

        await new MoveItemAction().MoveItemAsync(player, FirstSlot, Storages.Inventory, SecondSlot, Storages.Inventory).ConfigureAwait(false);

        Assert.That(GetStacks(player), Is.EqualTo(expected));
    }

    /// <summary>
    /// Another jewel doesn't join.
    /// </summary>
    [Test]
    public async ValueTask OtherJewelDoesNotJoinAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await this.AddAsync(player, FirstSlot, 1).ConfigureAwait(false);
        await AddAsync(player, SecondSlot, new ItemDefinition { Group = 14, Number = 14, Width = 1, Height = 1, Durability = 1 }, 1).ConfigureAwait(false);

        await new MoveItemAction().MoveItemAsync(player, FirstSlot, Storages.Inventory, SecondSlot, Storages.Inventory).ConfigureAwait(false);

        Assert.That(GetStacks(player), Is.EqualTo(new[] { 1, 1 }));
    }

    /// <summary>
    /// One jewel is taken off the stack and gets its own slot.
    /// </summary>
    [Test]
    public async ValueTask OneJewelIsTakenOffAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var stack = await this.AddAsync(player, FirstSlot, 10).ConfigureAwait(false);

        await new SplitJewelStackAction().SplitAsync(player, FirstSlot).ConfigureAwait(false);

        Assert.That(stack.Durability, Is.EqualTo(9));
        var single = player.Inventory!.Items.Single(item => item != stack);
        Assert.That((single.Definition, single.Durability), Is.EqualTo((this._bless, 1.0)));
        Assert.That(single.ItemSlot, Is.GreaterThanOrEqualTo(InventoryConstants.EquippableSlotsCount));
        Mock.Get(player.ViewPlugIns.GetPlugIn<IItemDurabilityChangedPlugIn>()!).Verify(v => v.ItemDurabilityChangedAsync(stack, false), Times.Once);
        Mock.Get(player.ViewPlugIns.GetPlugIn<IItemAppearPlugIn>()!).Verify(v => v.ItemAppearAsync(single), Times.Once);
    }

    /// <summary>
    /// Nothing changes with a single jewel, an empty slot, another stack or a full inventory.
    /// </summary>
    [Test]
    public async ValueTask NothingIsTakenOffAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await this.AddAsync(player, FirstSlot, 1).ConfigureAwait(false);
        await AddAsync(player, SecondSlot, new ItemDefinition { Group = 14, Number = 1, Width = 1, Height = 1, Durability = 3 }, 3).ConfigureAwait(false);
        await new SplitJewelStackAction().SplitAsync(player, FirstSlot).ConfigureAwait(false);
        await new SplitJewelStackAction().SplitAsync(player, SecondSlot).ConfigureAwait(false);
        await new SplitJewelStackAction().SplitAsync(player, 30).ConfigureAwait(false);
        await new SplitJewelStackAction().SplitAsync(player, byte.MaxValue).ConfigureAwait(false);
        Assert.That(GetStacks(player), Is.EqualTo(new[] { 1, 3 }));

        while (await player.Inventory!.AddItemAsync(this.CreateJewels(player, 7)).ConfigureAwait(false))
        {
            // until it's full
        }

        var before = GetStacks(player);
        await new SplitJewelStackAction().SplitAsync(player, 30).ConfigureAwait(false);
        Assert.That(player.Inventory.GetItem(30)!.Durability, Is.EqualTo(7));
        Assert.That(GetStacks(player), Is.EqualTo(before));
    }

    /// <summary>
    /// Nothing is taken off during a trade, because its cancellation brings back the items as they were in the beginning.
    /// </summary>
    [Test]
    public async ValueTask NothingIsTakenOffDuringTradeAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var partner = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await this.AddAsync(player, FirstSlot, 10).ConfigureAwait(false);
        await new TradeRequestAction().RequestTradeAsync(player, partner).ConfigureAwait(false);
        await new TradeAcceptAction().HandleTradeAcceptAsync(partner, true).ConfigureAwait(false);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.TradeOpened));

        await new SplitJewelStackAction().SplitAsync(player, FirstSlot).ConfigureAwait(false);
        await new TradeCancelAction().CancelTradeAsync(player).ConfigureAwait(false);

        Assert.That(GetStacks(player), Is.EqualTo(new[] { 10 }));
    }

    /// <summary>
    /// The button joins all jewels to as few stacks as possible, which are in the first slots.
    /// </summary>
    /// <param name="stacks">The stacks of the player, one slot after the other.</param>
    /// <param name="expected">The expected stacks, one slot after the other.</param>
    [TestCase(new int[0], new int[0])]
    [TestCase(new[] { 1 }, new[] { 1 })]
    [TestCase(new[] { 1, 1, 1 }, new[] { 3 })]
    [TestCase(new[] { 30, 30 }, new[] { 30, 30 })]
    [TestCase(new[] { 29, 1 }, new[] { 30 })]
    [TestCase(new[] { 20, 15, 10 }, new[] { 30, 15 })]
    [TestCase(new[] { 5, 30, 7 }, new[] { 30, 12 })]
    [TestCase(new[] { 29, 29, 29 }, new[] { 30, 30, 27 })]
    [TestCase(new[] { 1, 30, 30, 1 }, new[] { 30, 30, 2 })]
    public async ValueTask ButtonJoinsJewelsAsync(int[] stacks, int[] expected)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        for (var i = 0; i < stacks.Length; i++)
        {
            await this.AddAsync(player, (byte)(FirstSlot + i), stacks[i]).ConfigureAwait(false);
        }

        await new JoinJewelStacksAction().JoinAsync(player).ConfigureAwait(false);

        var slots = player.Inventory!.Items.OrderBy(item => item.ItemSlot).ToList();
        Assert.That(slots.Select(item => (int)item.Durability), Is.EqualTo(expected));
        Assert.That(slots.Select(item => (int)item.ItemSlot), Is.EqualTo(Enumerable.Range(FirstSlot, expected.Length)));
    }

    /// <summary>
    /// The client gets every changed stack and every slot which is free now, and nothing when there's nothing to join.
    /// </summary>
    [Test]
    public async ValueTask ButtonUpdatesClientAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var first = await this.AddAsync(player, FirstSlot, 25).ConfigureAwait(false);
        var second = await this.AddAsync(player, SecondSlot, 10).ConfigureAwait(false);
        await this.AddAsync(player, SecondSlot + 1, 1).ConfigureAwait(false);
        var removed = Mock.Get(player.ViewPlugIns.GetPlugIn<IItemRemovedPlugIn>()!);
        var changed = Mock.Get(player.ViewPlugIns.GetPlugIn<IItemDurabilityChangedPlugIn>()!);

        await new JoinJewelStacksAction().JoinAsync(player).ConfigureAwait(false);
        Assert.That((first.Durability, second.Durability), Is.EqualTo((30d, 6d)));

        // The second click has nothing to do.
        await new JoinJewelStacksAction().JoinAsync(player).ConfigureAwait(false);
        removed.Verify(v => v.RemoveItemAsync(SecondSlot + 1), Times.Once);
        removed.VerifyNoOtherCalls();
        changed.Verify(v => v.ItemDurabilityChangedAsync(first, false), Times.Once);
        changed.Verify(v => v.ItemDurabilityChangedAsync(second, false), Times.Once);
        changed.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Different jewels stay apart, and everything which isn't one of the six jewels stays as it is.
    /// </summary>
    [Test]
    public async ValueTask ButtonLeavesOtherItemsAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var soul = new ItemDefinition { Group = 14, Number = 14, Width = 1, Height = 1, Durability = 1 };
        var gemstone = new ItemDefinition { Group = 14, Number = 41, Width = 1, Height = 1, Durability = 1 };
        var potion = new ItemDefinition { Group = 14, Number = 1, Width = 1, Height = 1, Durability = 3 };
        var slot = FirstSlot;
        foreach (var definition in new[] { this._bless, soul, gemstone, potion, this._bundle, this._bless, soul, gemstone, potion, this._bundle, this._bless })
        {
            await AddAsync(player, slot++, definition, 1).ConfigureAwait(false);
        }

        await new JoinJewelStacksAction().JoinAsync(player).ConfigureAwait(false);

        int[] StacksOf(ItemDefinition definition) => player.Inventory!.Items.Where(item => item.Definition == definition).Select(item => (int)item.Durability).ToArray();
        Assert.That(StacksOf(this._bless), Is.EqualTo(new[] { 3 }));
        Assert.That(StacksOf(soul), Is.EqualTo(new[] { 2 }));
        Assert.That(StacksOf(gemstone), Is.EqualTo(new[] { 1, 1 }));
        Assert.That(StacksOf(potion), Is.EqualTo(new[] { 1, 1 }));
        Assert.That(StacksOf(this._bundle), Is.EqualTo(new[] { 1, 1 }));
    }

    /// <summary>
    /// The joined jewels are deleted from the database, and no jewel gets lost or doubled in a full inventory.
    /// </summary>
    [Test]
    public async ValueTask ButtonKeepsNumberOfJewelsAsync()
    {
        var (player, _, _) = await CreateObservedPlayerAsync().ConfigureAwait(false);
        var random = new Random(20270101);
        var items = new List<Item>();
        while (true)
        {
            var item = this.CreateJewels(player, random.Next(1, 31));
            if (!await player.Inventory!.AddItemAsync(item).ConfigureAwait(false))
            {
                break;
            }

            items.Add(item);
        }

        var before = GetStacks(player).Sum();
        await new JoinJewelStacksAction().JoinAsync(player).ConfigureAwait(false);

        var stacks = GetStacks(player);
        Assert.That(stacks.Sum(), Is.EqualTo(before));
        Assert.That(stacks, Has.Length.EqualTo((before + 29) / 30));
        Assert.That(stacks.Skip(1), Is.All.EqualTo(30));
        Assert.That(items.Except(player.Inventory!.Items).All(item => item.Durability == 0), Is.True);
        Assert.That(await player.SaveProgressAsync().ConfigureAwait(false), Is.True);
    }

    /// <summary>
    /// Nothing is joined during a trade, because its cancellation brings back the items as they were in the beginning.
    /// </summary>
    [Test]
    public async ValueTask ButtonDoesNothingDuringTradeAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var partner = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await this.AddAsync(player, FirstSlot, 10).ConfigureAwait(false);
        await this.AddAsync(player, SecondSlot, 5).ConfigureAwait(false);
        await new TradeRequestAction().RequestTradeAsync(player, partner).ConfigureAwait(false);
        await new TradeAcceptAction().HandleTradeAcceptAsync(partner, true).ConfigureAwait(false);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.TradeOpened));

        await new JoinJewelStacksAction().JoinAsync(player).ConfigureAwait(false);
        Assert.That(GetStacks(player), Is.EqualTo(new[] { 5, 10 }));

        await new TradeCancelAction().CancelTradeAsync(player).ConfigureAwait(false);
        Assert.That(GetStacks(player), Is.EqualTo(new[] { 5, 10 }));
        await new JoinJewelStacksAction().JoinAsync(player).ConfigureAwait(false);
        Assert.That(GetStacks(player), Is.EqualTo(new[] { 15 }));
    }

    /// <summary>
    /// At an NPC, the jewels are joined, but not while a crafting could be cancelled.
    /// </summary>
    /// <param name="isCrafting">If set to <c>true</c>, the NPC offers a crafting.</param>
    /// <param name="expected">The expected stacks.</param>
    [TestCase(false, new[] { 15 })]
    [TestCase(true, new[] { 5, 10 })]
    public async ValueTask ButtonAtNpcAsync(bool isCrafting, int[] expected)
    {
        var player = await this.CreatePlayerAtLahapAsync().ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.NpcDialogOpened).ConfigureAwait(false);
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.NpcDialogOpened));
        await this.AddAsync(player, FirstSlot, 10).ConfigureAwait(false);
        await this.AddAsync(player, SecondSlot, 5).ConfigureAwait(false);
        if (isCrafting)
        {
            player.BackupInventory = new BackupItemStorage(player.Inventory!.ItemStorage);
        }

        await new JoinJewelStacksAction().JoinAsync(player).ConfigureAwait(false);
        Assert.That(GetStacks(player), Is.EqualTo(expected));
    }

    /// <summary>
    /// Jewels which are picked up stay separate, although there is a stack with room for them.
    /// </summary>
    /// <param name="pieces">The number of jewels in each drop.</param>
    /// <param name="expected">The expected stacks.</param>
    [TestCase(1, new[] { 1, 1, 1, 5 })]
    [TestCase(10, new[] { 5, 10, 10, 10 })]
    public async ValueTask PickedUpJewelsStaySeparateAsync(int pieces, int[] expected)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await this.AddAsync(player, FirstSlot, 5).ConfigureAwait(false);

        for (var i = 0; i < 3; i++)
        {
            var item = new TemporaryItem { Definition = this._bless, Durability = pieces };
            var (success, stackTarget) = await new DroppedItem(item, player.Position, player.CurrentMap!, null, null).TryPickUpByAsync(player).ConfigureAwait(false);
            Assert.That(success, Is.True);
            Assert.That(stackTarget, Is.Null);
        }

        Assert.That(GetStacks(player), Is.EqualTo(expected));
    }

    /// <summary>
    /// A jewel stays on the ground when the inventory has no free slot. It doesn't go onto the stack either.
    /// </summary>
    [Test]
    public async ValueTask PickedUpJewelNeedsFreeSlotAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var stack = await this.AddAsync(player, FirstSlot, 5).ConfigureAwait(false);
        foreach (var slot in player.Inventory!.FreeSlots.ToList())
        {
            await AddAsync(player, slot, this._bundle, 1).ConfigureAwait(false);
        }

        var drop = new DroppedItem(new TemporaryItem { Definition = this._bless, Durability = 1 }, player.Position, player.CurrentMap!, null, null);
        var (success, _) = await drop.TryPickUpByAsync(player).ConfigureAwait(false);

        Assert.That(success, Is.False);
        Assert.That(stack.Durability, Is.EqualTo(5));
        Assert.That(drop.Item.Durability, Is.EqualTo(1));
    }

    /// <summary>
    /// Silver Medals still go onto the stack when they're picked up.
    /// </summary>
    [Test]
    public async ValueTask PickedUpMedalsJoinAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await this.AddMedalsAsync(player, 5).ConfigureAwait(false);

        for (var i = 0; i < 3; i++)
        {
            var item = new TemporaryItem { Definition = this._medal, Level = ItemExtensions.SilverMedalLevel, Durability = 1 };
            var (success, _) = await new DroppedItem(item, player.Position, player.CurrentMap!, null, null).TryPickUpByAsync(player).ConfigureAwait(false);
            Assert.That(success, Is.True);
        }

        Assert.That(GetStacks(player), Is.EqualTo(new[] { 8 }));
    }

    /// <summary>
    /// The row of thrown medals is deleted only after the stack which got them is saved. Otherwise, a crash in between would destroy them.
    /// </summary>
    /// <param name="canSave">If set to <c>true</c>, the player can be saved.</param>
    /// <param name="expected">The expected steps.</param>
    [TestCase(true, new[] { "player", "row" })]
    [TestCase(false, new string[0])]
    public async ValueTask PickedUpStackIsSavedBeforeRowIsDeletedAsync(bool canSave, string[] expected)
    {
        var (player, faults, steps) = await CreateObservedPlayerAsync().ConfigureAwait(false);
        await this.AddMedalsAsync(player, 5).ConfigureAwait(false);
        if (!canSave)
        {
            faults.UnsaveablePlayers.Add(player.PersistenceContext);
        }

        var drop = new DroppedItem(this.CreateMedals(player, 20), player.Position, player.CurrentMap!, player, null, true);
        var (success, _) = await drop.TryPickUpByAsync(player).ConfigureAwait(false);

        Assert.That(success, Is.True);
        Assert.That(GetStacks(player), Is.EqualTo(new[] { 25 }));
        Assert.That(steps, Is.EqualTo(expected));
    }

    /// <summary>
    /// The filled stack is also saved when the rest of the thrown medals finds no room.
    /// </summary>
    [Test]
    public async ValueTask FilledStackIsSavedWhenRestStaysOnGroundAsync()
    {
        var (player, _, steps) = await CreateObservedPlayerAsync().ConfigureAwait(false);
        var stack = await this.AddMedalsAsync(player, 250).ConfigureAwait(false);
        foreach (var slot in player.Inventory!.FreeSlots.ToList())
        {
            await AddAsync(player, slot, this._bundle, 1).ConfigureAwait(false);
        }

        var drop = new DroppedItem(this.CreateMedals(player, 20), player.Position, player.CurrentMap!, player, null, true);
        var (success, _) = await drop.TryPickUpByAsync(player).ConfigureAwait(false);

        Assert.That(success, Is.False);
        Assert.That(stack.Durability, Is.EqualTo(255));
        Assert.That(drop.Item.Durability, Is.EqualTo(15));
        Assert.That(steps, Is.EqualTo(new[] { "player" }));
    }

    /// <summary>
    /// A stack is worth as much as its jewels.
    /// </summary>
    [Test]
    public async ValueTask PriceIsPerJewelAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var definition = new Persistence.BasicModel.ItemDefinition { Group = 14, Number = 13, Width = 1, Height = 1, Durability = 1, Value = 150 };
        definition.PriceDefinition = new Persistence.BasicModel.ItemPriceDefinition { CraftingReferencePrice = 100_000 };
        var single = await AddAsync(player, FirstSlot, definition, 1).ConfigureAwait(false);
        var stack = await AddAsync(player, SecondSlot, definition, 7).ConfigureAwait(false);
        var calculator = new ItemPriceCalculator();

        Assert.That(calculator.CalculateFinalOldBuyingPrice(single), Is.EqualTo(100_000));
        Assert.That(calculator.CalculateFinalOldBuyingPrice(stack), Is.EqualTo(700_000));
        Assert.That(calculator.CalculateFinalBuyingPrice(single), Is.GreaterThan(0));
        Assert.That(calculator.CalculateFinalBuyingPrice(stack), Is.EqualTo(calculator.CalculateFinalBuyingPrice(single) * 7));
    }

    /// <summary>
    /// A crafting which needs one jewel doesn't take a stack, because the other jewels would be lost.
    /// </summary>
    /// <param name="pieces">The number of jewels.</param>
    /// <param name="maximum">The maximum number of jewels for the crafting; 0, if there's none.</param>
    /// <param name="expected">The expected result; <c>null</c>, if the crafting is possible.</param>
    [TestCase(1, 1, null)]
    [TestCase(2, 1, CraftingResult.TooManyItems)]
    [TestCase(30, 0, null)]
    public async ValueTask CraftingChecksPiecesAsync(int pieces, int maximum, CraftingResult? expected)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await player.TemporaryStorage!.AddItemAsync(this.CreateJewels(player, pieces)).ConfigureAwait(false);

        var result = new SimpleItemCraftingHandler(this.CreateCrafting(1, maximum)).TryGetRequiredItems(player, out _, out _);

        Assert.That(result, Is.EqualTo(expected));
    }

    /// <summary>
    /// Each jewel of a stack gives a result, if the crafting allows several of them.
    /// </summary>
    /// <param name="pieces">The number of jewels.</param>
    /// <param name="expected">The expected result of the crafting.</param>
    /// <param name="results">The expected number of created items.</param>
    [TestCase(1, CraftingResult.Success, 1)]
    [TestCase(10, CraftingResult.Success, 10)]
    public async ValueTask EachJewelGivesResultAsync(int pieces, CraftingResult expected, int results)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await player.TemporaryStorage!.AddItemAsync(this.CreateJewels(player, pieces)).ConfigureAwait(false);
        var potion = new Persistence.BasicModel.ItemDefinition { Group = 14, Number = 7, Width = 1, Height = 1, Durability = 10 };
        var settings = this.CreateCrafting(1, 0);
        settings.MultipleAllowed = true;
        settings.SuccessPercent = 100;
        settings.RequiredItems.Single().Reference = 1;
        settings.ResultItems.Add(new Persistence.BasicModel.ItemCraftingResultItem { ItemDefinition = potion, Durability = 10 });

        var (result, _) = await new SimpleItemCraftingHandler(settings).DoMixAsync(player, 0).ConfigureAwait(false);

        Assert.That(result, Is.EqualTo(expected));
        Assert.That(player.TemporaryStorage.Items.Count(item => item.Definition == potion), Is.EqualTo(results));
        Assert.That(player.TemporaryStorage.Items.Any(item => item.Definition == this._bless), Is.False);
    }

    /// <summary>
    /// Lahap takes the pieces out of stacks and makes the same stack which the player makes by hand.
    /// </summary>
    [Test]
    public async ValueTask LahapMakesStackAsync()
    {
        var player = await this.CreatePlayerAtLahapAsync().ConfigureAwait(false);
        await this.AddAsync(player, FirstSlot, 4).ConfigureAwait(false);
        await this.AddAsync(player, SecondSlot, 25).ConfigureAwait(false);

        await new ItemStackAction().StackItemsAsync(player, 0, 30).ConfigureAwait(false);
        Assert.That(GetStacks(player), Is.EqualTo(new[] { 4, 25 }), "29 are too few");

        await new ItemStackAction().StackItemsAsync(player, 0, 20).ConfigureAwait(false);
        Assert.That(GetStacks(player), Is.EqualTo(new[] { 9, 20 }));
        Assert.That(player.Inventory!.Items.All(item => item.Definition == this._bless && item.Level == 0), Is.True);

        // One is taken off by a right click and the others join by hand, without Lahap.
        var stack = player.Inventory.Items.Single(item => item.Durability == 20);
        await new SplitJewelStackAction().SplitAsync(player, stack.ItemSlot).ConfigureAwait(false);
        Assert.That(GetStacks(player), Is.EqualTo(new[] { 1, 9, 19 }));
        await new MoveItemAction().MoveItemAsync(player, SecondSlot, Storages.Inventory, stack.ItemSlot, Storages.Inventory).ConfigureAwait(false);
        Assert.That(GetStacks(player), Is.EqualTo(new[] { 1, 28 }));
    }

    /// <summary>
    /// A stack of the requested size stays, and nobody pays for getting the same one again.
    /// </summary>
    /// <param name="stacks">The stacks of the player.</param>
    /// <param name="requested">The requested size.</param>
    /// <param name="expected">The expected stacks.</param>
    /// <param name="fee">The expected fee.</param>
    [TestCase(new[] { 30 }, 30, new[] { 30 }, 0)]
    [TestCase(new[] { 30, 29 }, 30, new[] { 29, 30 }, 0)]
    [TestCase(new[] { 10, 10, 10 }, 10, new[] { 10, 10, 10 }, 0)]
    [TestCase(new[] { 10, 10, 10 }, 30, new[] { 30 }, 1_500_000)]
    [TestCase(new[] { 30 }, 10, new[] { 10, 20 }, 500_000)]
    [TestCase(new[] { 30, 7, 5 }, 10, new[] { 2, 10, 30 }, 500_000)]
    public async ValueTask LahapLeavesStackOfRequestedSizeAsync(int[] stacks, int requested, int[] expected, int fee)
    {
        var player = await this.CreatePlayerAtLahapAsync().ConfigureAwait(false);
        for (var i = 0; i < stacks.Length; i++)
        {
            await this.AddAsync(player, (byte)(FirstSlot + i), stacks[i]).ConfigureAwait(false);
        }

        var money = player.Money;
        await new ItemStackAction().StackItemsAsync(player, 0, (byte)requested).ConfigureAwait(false);
        Assert.That(GetStacks(player), Is.EqualTo(expected));
        Assert.That(money - player.Money, Is.EqualTo(fee));
    }

    /// <summary>
    /// A bundle which is still there gives its jewels back as one stack.
    /// </summary>
    [Test]
    public async ValueTask LahapDismantlesBundleToStackAsync()
    {
        var player = await this.CreatePlayerAtLahapAsync().ConfigureAwait(false);
        await player.Inventory!.AddItemAsync(FirstSlot, this.CreateBundle(player)).ConfigureAwait(false);

        await new ItemStackAction().UnstackItemsAsync(player, 0, FirstSlot).ConfigureAwait(false);
        Assert.That(GetStacks(player), Is.EqualTo(new[] { 20 }));
        Assert.That(player.Inventory.Items.Single().Definition, Is.EqualTo(this._bless));
    }

    /// <summary>
    /// The jewels which can't be stacked still become a bundle.
    /// </summary>
    [Test]
    public async ValueTask LahapStillBundlesOtherJewelsAsync()
    {
        var player = await this.CreatePlayerAtLahapAsync().ConfigureAwait(false);
        var gemstone = new Persistence.BasicModel.ItemDefinition { Name = "Gemstone", Group = 14, Number = 41, Width = 1, Height = 1, Durability = 1 };
        var bundle = new Persistence.BasicModel.ItemDefinition { Name = "Gemstone (bundle)", Group = 12, Number = 139, Width = 1, Height = 1, Durability = 1 };
        player.GameContext.Configuration.JewelMixes.Add(new Persistence.BasicModel.JewelMix { Number = 5, SingleJewel = gemstone, MixedJewel = bundle });
        for (byte i = 0; i < 20; i++)
        {
            await AddAsync(player, (byte)(FirstSlot + i), gemstone, 1).ConfigureAwait(false);
        }

        await new ItemStackAction().StackItemsAsync(player, 5, 20).ConfigureAwait(false);
        var item = player.Inventory!.Items.Single();
        Assert.That((item.Definition, item.Level, item.Durability), Is.EqualTo(((ItemDefinition)bundle, (byte)1, 1d)));
    }

    /// <summary>
    /// With a full inventory, a part of a big stack can't become another one, because there's no slot for it.
    /// </summary>
    [Test]
    public async ValueTask LahapNeedsSlotForPartOfStackAsync()
    {
        var player = await this.CreatePlayerAtLahapAsync().ConfigureAwait(false);
        while (await player.Inventory!.AddItemAsync(this.CreateJewels(player, 30)).ConfigureAwait(false))
        {
            // until it's full
        }

        var before = GetStacks(player);
        var money = player.Money;
        await new ItemStackAction().StackItemsAsync(player, 0, 10).ConfigureAwait(false);
        Assert.That(GetStacks(player), Is.EqualTo(before));
        Assert.That(player.Money, Is.EqualTo(money));
    }

    /// <summary>
    /// A jewel of a stack is used, and the client gets the rest of the stack back into its slot.
    /// </summary>
    /// <param name="pieces">The number of jewels.</param>
    [TestCase(1)]
    [TestCase(5)]
    public async ValueTask JewelOfStackIsUsedAsync(int pieces)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(GameContextTestHelper.CreateGameContext()).ConfigureAwait(false);
        var stack = await this.AddAsync(player, FirstSlot, pieces).ConfigureAwait(false);
        var sword = await AddAsync(player, SecondSlot, new Persistence.BasicModel.ItemDefinition { Width = 1, Height = 1, MaximumItemLevel = 15, Durability = 20, ItemSlot = new Persistence.BasicModel.ItemSlotType { ItemSlots = { 0 } } }, 20).ConfigureAwait(false);

        await new ItemConsumeAction().HandleConsumeRequestAsync(player, FirstSlot, SecondSlot, FruitUsage.Undefined).ConfigureAwait(false);

        Assert.That(sword.Level, Is.EqualTo(1));
        Assert.That(player.Inventory!.GetItem(FirstSlot)?.Durability ?? 0, Is.EqualTo(pieces - 1));
        Mock.Get(player.ViewPlugIns.GetPlugIn<IItemMoveFailedPlugIn>()!).Verify(v => v.ItemMoveFailedAsync(stack), Times.Exactly(pieces > 1 ? 1 : 0));
    }

    /// <summary>
    /// A price is paid with whole items first, and with a part of a stack if there's no other way.
    /// </summary>
    /// <param name="stacks">The stacks of the player. Negative numbers are bundles.</param>
    /// <param name="price">The price.</param>
    /// <param name="whole">The expected whole items.</param>
    /// <param name="part">The expected part of a stack.</param>
    [TestCase(new[] { 30, 5, 1 }, 6, new[] { 1, 5 }, 0)]
    [TestCase(new[] { 30, 5, 1 }, 7, new[] { 1, 5 }, 1)]
    [TestCase(new[] { 30 }, 7, new int[0], 7)]
    [TestCase(new[] { 30, 5, 1 }, 35, new[] { 5, 30 }, 0)]
    [TestCase(new[] { 30, 5, 1 }, 33, new[] { 1, 5 }, 27)]
    [TestCase(new[] { -20, 8 }, 25, new[] { 20 }, 5)]
    public async ValueTask PriceIsPaidWithPartOfStackAsync(int[] stacks, int price, int[] whole, int part)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var rows = stacks.Select(pieces => (Item: pieces > 0 ? this.CreateJewels(player, pieces) : this.CreateBundle(player), Pieces: Math.Abs(pieces))).ToList();

        var selection = ItemShopCurrencyExchange.SelectRowsAndPart(rows, price);

        Assert.That(selection, Is.Not.Null);
        Assert.That(selection!.Value.Rows.Select(row => row.Pieces).Order(), Is.EqualTo(whole));
        Assert.That(selection.Value.Part?.Pieces ?? 0, Is.EqualTo(part));
    }

    /// <summary>
    /// A bundle isn't split.
    /// </summary>
    [Test]
    public async ValueTask BundleIsNotSplitAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);

        Assert.That(ItemShopCurrencyExchange.SelectRowsAndPart([(this.CreateBundle(player), 20)], 5), Is.Null);
    }

    private static async ValueTask<(Player Player, PlayerStoreFaultContextProvider Faults, List<string> Steps)> CreateObservedPlayerAsync()
    {
        var faults = new PlayerStoreFaultContextProvider(new Persistence.InMemory.InMemoryPersistenceContextProvider());
        var player = await PlayerTestHelper.CreatePlayerAsync(GameContextTestHelper.CreateGameContext(contextProvider: faults)).ConfigureAwait(false);
        var steps = new List<string>();
        faults.BeforePlayerSave = () => steps.Add("player");
        faults.BeforeSave = () =>
        {
            steps.Add("row");
            return Task.CompletedTask;
        };
        return (player, faults, steps);
    }

    private static int[] GetStacks(Player player) => player.Inventory!.Items.Select(item => (int)item.Durability).Order().ToArray();

    private static async ValueTask<Item> AddAsync(Player player, byte slot, ItemDefinition definition, int pieces)
    {
        var item = player.PersistenceContext.CreateNew<Item>();
        (item.Definition, item.Durability) = (definition, pieces);
        Assert.That(await player.Inventory!.AddItemAsync(slot, item).ConfigureAwait(false), Is.True);
        return item;
    }

    private ValueTask<Item> AddAsync(Player player, byte slot, int pieces) => AddAsync(player, slot, this._bless, pieces);

    private Item CreateJewels(Player player, int pieces)
    {
        var item = player.PersistenceContext.CreateNew<Item>();
        (item.Definition, item.Durability) = (this._bless, pieces);
        return item;
    }

    private Item CreateMedals(Player player, int pieces)
    {
        var item = player.PersistenceContext.CreateNew<Item>();
        (item.Definition, item.Level, item.Durability) = (this._medal, ItemExtensions.SilverMedalLevel, pieces);
        return item;
    }

    private async ValueTask<Item> AddMedalsAsync(Player player, int pieces)
    {
        var item = this.CreateMedals(player, pieces);
        Assert.That(await player.Inventory!.AddItemAsync(FirstSlot, item).ConfigureAwait(false), Is.True);
        return item;
    }

    private Item CreateBundle(Player player)
    {
        var item = player.PersistenceContext.CreateNew<Item>();
        (item.Definition, item.Level, item.Durability) = (this._bundle, 1, 1);
        return item;
    }

    private Persistence.BasicModel.SimpleCraftingSettings CreateCrafting(byte minimum, int maximum)
    {
        var requiredItem = new Persistence.BasicModel.ItemCraftingRequiredItem { MinimumAmount = minimum, MaximumAmount = (byte)maximum, MaximumItemLevel = 15 };
        requiredItem.PossibleItems.Add(this._bless);
        var settings = new Persistence.BasicModel.SimpleCraftingSettings();
        settings.RequiredItems.Add(requiredItem);
        return settings;
    }

    private async ValueTask<Player> CreatePlayerAtLahapAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(GameContextTestHelper.CreateGameContext()).ConfigureAwait(false);
        player.GameContext.Configuration.JewelMixes.Add(new Persistence.BasicModel.JewelMix { Number = 0, SingleJewel = this._bless, MixedJewel = this._bundle });
        player.GameContext.Configuration.MaximumInventoryMoney = int.MaxValue;
        player.TryAddMoney(100_000_000);
        var definition = new MUnique.OpenMU.DataModel.Configuration.MonsterDefinition { NpcWindow = MUnique.OpenMU.DataModel.Configuration.NpcWindow.Lahap };
        player.OpenedNpc = new NonPlayerCharacter(new MUnique.OpenMU.DataModel.Configuration.MonsterSpawnArea(), definition, player.CurrentMap!);
        return player;
    }
}
