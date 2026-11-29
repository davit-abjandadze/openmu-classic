// <copyright file="MagicBackpackConsumeHandlerPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.ItemConsumeActions;

/// <summary>
/// Tests the <see cref="MagicBackpackConsumeHandlerPlugIn"/>.
/// </summary>
[TestFixture]
public class MagicBackpackConsumeHandlerPlugInTest
{
    private const byte BackpackSlot = 12;

    /// <summary>
    /// Tests that the backpack unlocks one inventory extension and is used up.
    /// </summary>
    [Test]
    public async Task BackpackUnlocksOneExtensionAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.SelectedCharacter!.InventoryExtensions = 1;
        var backpack = await AddBackpackAsync(player).ConfigureAwait(false);

        var consumed = await new MagicBackpackConsumeHandlerPlugIn().ConsumeItemAsync(player, backpack, null, FruitUsage.Undefined).ConfigureAwait(false);

        Assert.That(consumed, Is.True);
        Assert.That(backpack.Durability, Is.EqualTo(0));
        Assert.That(player.SelectedCharacter.InventoryExtensions, Is.EqualTo(2));
    }

    /// <summary>
    /// Tests that the backpack isn't used up when all extensions which the client supports are unlocked.
    /// </summary>
    [Test]
    public async Task BackpackIsNotConsumedWhenFullyExtendedAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.SelectedCharacter!.InventoryExtensions = InventoryConstants.MaximumNumberOfExtensions;
        var backpack = await AddBackpackAsync(player).ConfigureAwait(false);

        var consumed = await new MagicBackpackConsumeHandlerPlugIn().ConsumeItemAsync(player, backpack, null, FruitUsage.Undefined).ConfigureAwait(false);

        Assert.That(consumed, Is.False);
        Assert.That(backpack.Durability, Is.EqualTo(1));
        Assert.That(player.SelectedCharacter.InventoryExtensions, Is.EqualTo(InventoryConstants.MaximumNumberOfExtensions));
    }

    private static async ValueTask<Item> AddBackpackAsync(Player player)
    {
        var backpack = new Item
        {
            Definition = new ItemDefinition { Group = 14, Number = 162, Width = 1, Height = 1, Durability = 1 },
            Durability = 1,
            ItemSlot = BackpackSlot,
        };
        await player.Inventory!.AddItemAsync(BackpackSlot, backpack).ConfigureAwait(false);
        return backpack;
    }
}
