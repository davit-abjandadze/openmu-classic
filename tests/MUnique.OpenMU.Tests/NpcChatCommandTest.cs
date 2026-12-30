// <copyright file="NpcChatCommandTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

/// <summary>
/// Tests for the <see cref="NpcChatCommandPlugIn"/>.
/// </summary>
[TestFixture]
public class NpcChatCommandTest
{
    /// <summary>
    /// Nobody buys potions during a match of the Olympiad. A usual duel has no such rule.
    /// </summary>
    /// <param name="isDuel">If set to <c>true</c>, the player is in a duel.</param>
    /// <param name="isOlympiad">If set to <c>true</c>, it's a match of the Olympiad.</param>
    /// <param name="isOpened">If set to <c>true</c>, the store is expected to open.</param>
    [TestCase(false, false, true)]
    [TestCase(true, false, true)]
    [TestCase(true, true, false)]
    public async Task StoreIsClosedInOlympiadMatchAsync(bool isDuel, bool isOlympiad, bool isOpened)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var opponent = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var merchant = new Persistence.BasicModel.MonsterDefinition { Number = 253, NpcWindow = NpcWindow.Merchant, MerchantStore = new Persistence.BasicModel.ItemStorage() };
        var command = new NpcChatCommandPlugIn { Configuration = new NpcChatCommandPlugIn.NpcChatCommandConfiguration { OpenMerchantNpc = merchant } };
        if (isDuel)
        {
            player.DuelRoom = new DuelRoom(new Persistence.BasicModel.DuelArea(), player, opponent) { RestrictAssistance = isOlympiad };
        }

        try
        {
            await command.HandleCommandAsync(player, "/npc").ConfigureAwait(false);

            Assert.That(player.OpenedNpc?.Definition, Is.EqualTo(isOpened ? merchant : null));
        }
        finally
        {
            player.DuelRoom = null;
        }
    }
}
