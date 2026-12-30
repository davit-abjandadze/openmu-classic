// <copyright file="PickupMoneyLimitTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameLogic.Views.Inventory;
using MUnique.OpenMU.GameServer.RemoteView.Inventory;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Network.Packets.ServerToClient;

/// <summary>
/// Tests what a player gets answered who can't carry more zen.
/// </summary>
[TestFixture]
internal class PickupMoneyLimitTest
{
    /// <summary>
    /// Tests that the refusal is one which the client understands. It takes 0xFE for an update of the zen,
    /// which made it wait forever: then the player couldn't pick up anything anymore, e.g. the drop of a boss.
    /// </summary>
    [Test]
    public async ValueTask RefusalIsUnderstoodByTheClientAsync()
    {
        var player = await CreateFullPlayerAsync().ConfigureAwait(false);
        var answers = new List<ItemPickFailReason>();
        Mock.Get(player.ViewPlugIns.GetPlugIn<IItemPickUpFailedPlugIn>()!)
            .Setup(p => p.ItemPickUpFailedAsync(It.IsAny<ItemPickFailReason>()))
            .Callback<ItemPickFailReason>(answers.Add)
            .Returns(ValueTask.CompletedTask);

        await PickUpAsync(player, 2).ConfigureAwait(false);

        Assert.That(answers.Select(a => a.Convert()), Is.EqualTo(new[] { ItemPickUpRequestFailed.ItemPickUpFailReason.General, ItemPickUpRequestFailed.ItemPickUpFailReason.General }));
    }

    /// <summary>
    /// Tests that the player gets told why, but not again for every drop which the auto farm requests.
    /// </summary>
    [Test]
    public async ValueTask PlayerIsToldTheReasonOnceAsync()
    {
        var player = await CreateFullPlayerAsync().ConfigureAwait(false);

        await PickUpAsync(player, 5).ConfigureAwait(false);

        Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!)
            .Verify(p => p.ShowMessageAsync(It.Is<string>(m => m.Contains("zen")), MessageType.BlueNormal), Times.Once);
    }

    private static async ValueTask<Player> CreateFullPlayerAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.GameContext.Configuration.MaximumInventoryMoney = int.MaxValue;
        player.Money = int.MaxValue;
        return player;
    }

    private static async ValueTask PickUpAsync(Player player, int times)
    {
        var drop = new DroppedMoney(1000, player.Position, player.CurrentMap!);
        await player.CurrentMap!.AddAsync(drop).ConfigureAwait(false);
        var action = new PickupItemAction();
        for (var i = 0; i < times; i++)
        {
            await action.PickupItemAsync(player, drop.Id).ConfigureAwait(false);
        }
    }
}
