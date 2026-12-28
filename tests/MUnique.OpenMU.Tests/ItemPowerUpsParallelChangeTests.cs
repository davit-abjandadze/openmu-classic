// <copyright file="ItemPowerUpsParallelChangeTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.Threading;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Attributes;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using static MUnique.OpenMU.DataModel.InventoryConstants;

/// <summary>
/// Verifies that the power-ups of equipped items are applied exactly once, also when hits which land
/// at the same time change the durability factor of the items in parallel.
/// </summary>
[TestFixture]
public class ItemPowerUpsParallelChangeTests
{
    private const int Repetitions = 1000;

    private const float ItemDefense = 50;

    private const float SetDefense = 7;

    /// <summary>
    /// Changes the same item, or two different items, in parallel and checks that neither the bonuses
    /// of the items nor the ones of their set are left behind.
    /// </summary>
    /// <param name="sameItem">If set to <c>true</c>, both changes affect the same item.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async Task ParallelChangesApplyPowerUpsOnceAsync(bool sameItem)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var attributes = player.Attributes!;
        var defenseWithoutItems = attributes[Stats.DefenseBase];
        var setGroup = CreateSetGroup(player);
        var armor = CreateItem(player, setGroup);
        var pants = CreateItem(player, setGroup);
        Assert.That(await player.Inventory!.AddItemAsync(ArmorSlot, armor).ConfigureAwait(false), Is.True);
        Assert.That(await player.Inventory.AddItemAsync(PantsSlot, pants).ConfigureAwait(false), Is.True);

        var expectedDefense = defenseWithoutItems + (2 * ItemDefense) + SetDefense;
        Assert.That(attributes[Stats.DefenseBase], Is.EqualTo(expectedDefense), "Defense before the parallel changes");

        var storage = player.Inventory.AsInventoryStorage!;
        using var barrier = new Barrier(2);
        await Task.WhenAll(
            Task.Run(() => ChangeRepeatedlyAsync(armor)),
            Task.Run(() => ChangeRepeatedlyAsync(sameItem ? armor : pants))).WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);

        Assert.That(attributes[Stats.DefenseBase], Is.EqualTo(expectedDefense), "Defense after the parallel changes");

        await player.Inventory.RemoveItemAsync(armor).ConfigureAwait(false);
        await player.Inventory.RemoveItemAsync(pants).ConfigureAwait(false);
        Assert.That(attributes[Stats.DefenseBase], Is.EqualTo(defenseWithoutItems), "Defense without the items");

        async Task ChangeRepeatedlyAsync(Item item)
        {
            try
            {
                for (var i = 0; i < Repetitions; i++)
                {
                    barrier.SignalAndWait();
                    await storage.RaiseEquippedItemsChangedAsync(item, true, true).ConfigureAwait(false);
                }
            }
            finally
            {
                // When a change fails, the other task must not wait for this one.
                barrier.RemoveParticipant();
            }
        }
    }

    private static ItemSetGroup CreateSetGroup(Player player)
    {
        var powerUp = player.PersistenceContext.CreateNew<PowerUpDefinition>();
        powerUp.TargetAttribute = Stats.DefenseBase;
        powerUp.Boost = player.PersistenceContext.CreateNew<PowerUpDefinitionValue>();
        powerUp.Boost.ConstantValue.Value = SetDefense;
        powerUp.Boost.ConstantValue.AggregateType = AggregateType.AddRaw;
        var option = player.PersistenceContext.CreateNew<IncreasableItemOption>();
        option.Number = 1;
        option.PowerUpDefinition = powerUp;
        var setGroup = player.PersistenceContext.CreateNew<ItemSetGroup>();
        setGroup.AlwaysApplies = true;
        setGroup.MinimumItemCount = 2;
        setGroup.Options = player.PersistenceContext.CreateNew<ItemOptionDefinition>();
        setGroup.Options.PossibleOptions.Add(option);
        return setGroup;
    }

    private static Item CreateItem(Player player, ItemSetGroup setGroup)
    {
        var powerUp = player.PersistenceContext.CreateNew<ItemBasePowerUpDefinition>();
        powerUp.TargetAttribute = Stats.DefenseBase;
        powerUp.BaseValue = ItemDefense;
        powerUp.AggregateType = AggregateType.AddRaw;
        var definition = player.PersistenceContext.CreateNew<ItemDefinition>();
        definition.Width = 1;
        definition.Height = 1;
        definition.Durability = 100;
        definition.BasePowerUpAttributes.Add(powerUp);
        definition.PossibleItemSetGroups.Add(setGroup);
        var item = player.PersistenceContext.CreateNew<Item>();
        item.Definition = definition;
        item.Durability = 100;
        return item;
    }
}
