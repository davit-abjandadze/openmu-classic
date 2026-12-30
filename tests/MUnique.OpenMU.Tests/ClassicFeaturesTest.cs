// <copyright file="ClassicFeaturesTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.HuntingRewards;
using MUnique.OpenMU.GameLogic.ItemExchange;
using MUnique.OpenMU.GameLogic.MiniGames.Medals;
using MUnique.OpenMU.GameLogic.PlugIns.UnlockCharacterClass;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.GameLogic.TeamVsTeam;
using DataModelItemDefinition = MUnique.OpenMU.Persistence.BasicModel.ItemDefinition;

/// <summary>
/// Tests for the hunting points, the item exchange, the Team vs Team and the prestige for duels.
/// </summary>
[TestFixture]
public class ClassicFeaturesTest
{
    private static readonly DateTime Start = new(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Tests that hunting points are earned from level 400 on, one per minute, up to the daily maximum.
    /// </summary>
    [Test]
    public async Task HuntingPointsAsync()
    {
        var player = await CreatePlayerAsync(HuntingPointStats.All).ConfigureAwait(false);
        var plugIn = new HuntingPointsPlugIn();
        var configuration = new HuntingPointsConfiguration { MaximumHuntingTimePerDay = TimeSpan.FromMinutes(30) };

        player.Attributes![Stats.Level] = 399;
        Hunt(plugIn, player, configuration, Start, 10);
        Assert.That(player.Attributes[HuntingPointStats.Points], Is.EqualTo(0), "below the minimum level");

        player.Attributes[Stats.Level] = 400;
        // 10 minutes of hunting, plus the pause since the last kill, which counts with up to one minute.
        Hunt(plugIn, player, configuration, Start.AddHours(1), 10);
        Assert.That(player.Attributes[HuntingPointStats.Points], Is.EqualTo(11));

        Hunt(plugIn, player, configuration, Start.AddHours(1).AddMinutes(11), 60);
        Assert.That(player.Attributes[HuntingPointStats.Points], Is.EqualTo(30), "daily maximum of 30 minutes");

        Hunt(plugIn, player, configuration, Start.AddDays(1), 5);
        Assert.That(player.Attributes[HuntingPointStats.Points], Is.EqualTo(36), "next day");
    }

    /// <summary>
    /// Tests that the item exchange consumes only the confirmed items and rejects stale or repeated selections.
    /// </summary>
    [Test]
    public async Task ItemExchangeSelectsItemsAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var configuration = new ItemExchangeConfiguration();
        var cheap = await AddItemAsync(player, dropLevel: 45, excellent: true, slot: 20).ConfigureAwait(false);
        var middle = await AddItemAsync(player, dropLevel: 50, excellent: true, slot: 22).ConfigureAwait(false);
        await AddItemAsync(player, dropLevel: 60, excellent: true, slot: 24).ConfigureAwait(false);
        var expensive = await AddItemAsync(player, dropLevel: 70, excellent: true, slot: 26).ConfigureAwait(false);
        var low = await AddItemAsync(player, dropLevel: 30, excellent: true, slot: 28).ConfigureAwait(false);
        await AddItemAsync(player, dropLevel: 50, excellent: false, slot: 30).ConfigureAwait(false);
        await AddItemAsync(player, dropLevel: 45, excellent: true, slot: InventoryConstants.ArmorSlot).ConfigureAwait(false);

        var target = new DataModelItemDefinition { Name = "Dragon Armor", Width = 1, Height = 1, Durability = 50, IsActive = true };
        player.GameContext.Configuration.Items.Add(target);
        var exchange = new ItemExchangeChatCommandPlugIn { Configuration = configuration };
        var window = exchange.Open(player);
        Assert.That(window.Resolve(player.Inventory!, [20, 20, 22], target, configuration), Is.Null);
        Assert.That(window.Resolve(player.Inventory!, [20, 22], target, configuration), Is.Null);
        Assert.That(window.Resolve(player.Inventory!, [20, 22, 28], target, configuration), Is.Null);
        Assert.That(window.Resolve(player.Inventory!, [20, 22, 30], target, configuration), Is.Null);
        Assert.That(window.Resolve(player.Inventory!, [20, 22, InventoryConstants.ArmorSlot], target, configuration), Is.Null);
        expensive.Level++;
        Assert.That(await exchange.ConfirmAsync(player, window.Token, 0, [22, 24, 26]).ConfigureAwait(false), Is.Null);
        window = exchange.Open(player);
        await player.Inventory!.RemoveItemAsync(expensive).ConfigureAwait(false);
        var replacement = await AddItemAsync(player, dropLevel: 70, excellent: true, slot: 26).ConfigureAwait(false);
        Assert.That(await exchange.ConfirmAsync(player, window.Token, 0, [22, 24, 26]).ConfigureAwait(false), Is.Null);
        Assert.That(player.Inventory.GetItem(26), Is.SameAs(replacement));
        window = exchange.Open(player);
        var received = await exchange.ConfirmAsync(player, window.Token, 0, [22, 24, 26]).ConfigureAwait(false);
        Assert.That(received?.Definition, Is.SameAs(target));
        Assert.That(player.Inventory.GetItem(received!.ItemSlot), Is.SameAs(received));
        Assert.That(await exchange.ConfirmAsync(player, window.Token, 0, [22, 24, 26]).ConfigureAwait(false), Is.Null);
        Assert.That(player.Inventory.Items, Does.Contain(cheap).And.Contain(low).And.Not.Contain(middle).And.Not.Contain(replacement));
        Assert.That(player.Inventory.Items.Count(i => i.Definition == target), Is.EqualTo(1));
    }

    /// <summary>
    /// Tests that an item of a tier is exchanged for excellent items of its own or higher drop levels, but never for lower ones.
    /// </summary>
    [Test]
    public async Task ItemExchangeTierTakesItemsOfItsOrHigherDropLevelsAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var configuration = new ItemExchangeConfiguration();
        var target = new DataModelItemDefinition { Name = "Plate Armor", Group = 8 };
        var first = await AddItemAsync(player, dropLevel: 28, excellent: true, slot: 20).ConfigureAwait(false);
        var second = await AddItemAsync(player, dropLevel: 43, excellent: true, slot: 22).ConfigureAwait(false);
        await AddItemAsync(player, dropLevel: 20, excellent: true, slot: 24).ConfigureAwait(false);
        var higher = await AddItemAsync(player, dropLevel: 44, excellent: true, slot: 26).ConfigureAwait(false);
        await AddItemAsync(player, dropLevel: 70, excellent: true, slot: 28).ConfigureAwait(false);

        var chosen = new ExchangeSnapshot(player, configuration).Resolve(player.Inventory!, [20, 22, 26], target, configuration);
        var selected = ItemExchangeChatCommandPlugIn.SelectItems(player, configuration, target);

        Assert.That(chosen, Is.EquivalentTo(new[] { first, second, higher }), "the three chosen items of drop level 26 and more");
        Assert.That(selected, Is.EqualTo(new[] { first, second, higher }), "the three cheapest items of drop level 26 and more");
        Assert.That(configuration.FindTier("Dragon Armor")!.Accepts(43), Is.False, "a lower item never gives a higher one");
    }

    /// <summary>
    /// Tests that the chat command shows the cheapest items first and exchanges them only after the confirmation.
    /// </summary>
    [Test]
    public async Task ItemExchangeByChatNeedsConfirmationAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var target = new DataModelItemDefinition { Name = "Dragon Armor", Width = 1, Height = 1, Durability = 50, IsActive = true };
        player.GameContext.Configuration.Items.Add(target);
        var expensive = await AddItemAsync(player, dropLevel: 70, excellent: true, slot: 20).ConfigureAwait(false);
        await AddItemAsync(player, dropLevel: 45, excellent: true, slot: 22).ConfigureAwait(false);
        await AddItemAsync(player, dropLevel: 60, excellent: true, slot: 24).ConfigureAwait(false);
        await AddItemAsync(player, dropLevel: 50, excellent: true, slot: 26).ConfigureAwait(false);
        var low = await AddItemAsync(player, dropLevel: 43, excellent: true, slot: 28).ConfigureAwait(false);
        var equipped = await AddItemAsync(player, dropLevel: 45, excellent: true, slot: InventoryConstants.ArmorSlot).ConfigureAwait(false);
        var before = player.Inventory!.Items.ToList();
        var exchange = new ItemExchangeChatCommandPlugIn { Configuration = new ItemExchangeConfiguration() };

        await exchange.HandleCommandAsync(player, "/exchange").ConfigureAwait(false);
        await exchange.HandleCommandAsync(player, "/exchange dragon armor").ConfigureAwait(false);
        await exchange.HandleCommandAsync(player, "/exchange unknown armor yes").ConfigureAwait(false);
        Assert.That(player.Inventory.Items, Is.EquivalentTo(before), "nothing was confirmed");

        await exchange.HandleCommandAsync(player, "/exchange dragon armor yes").ConfigureAwait(false);
        var remaining = player.Inventory.Items.ToList();
        Assert.That(remaining, Has.Count.EqualTo(4));
        Assert.That(remaining, Does.Contain(expensive).And.Contain(low).And.Contain(equipped));
        Assert.That(remaining.Count(i => i.Definition == target), Is.EqualTo(1));

        await exchange.HandleCommandAsync(player, "/exchange dragon armor yes").ConfigureAwait(false);
        Assert.That(player.Inventory.Items, Is.EquivalentTo(remaining), "not enough items for another one");
    }

    /// <summary>
    /// Tests which items are taken for the items of the Boxes of Kundun: never the ones of a lower box, although the drop levels of the
    /// boxes overlap, and only weapons for a weapon.
    /// </summary>
    /// <param name="targetName">The name of the item which the player wants.</param>
    /// <param name="targetGroup">The group of the item which the player wants.</param>
    /// <param name="inputName">The name of the item which is given in.</param>
    /// <param name="inputGroup">The group of the item which is given in.</param>
    /// <param name="inputDropLevel">The drop level of the item which is given in.</param>
    /// <returns>Whether the item is taken.</returns>
    [TestCase("Great Dragon Gloves", 10, "Dark Phoenix Armor", 8, 100, ExpectedResult = false, TestName = "Dark Phoenix never gives Great Dragon")]
    [TestCase("Great Dragon Gloves", 10, "Thunder Hawk Armor", 8, 107, ExpectedResult = false, TestName = "Thunder Hawk never gives Great Dragon")]
    [TestCase("Great Dragon Gloves", 10, "Hurricane Boots", 11, 98, ExpectedResult = true, TestName = "Any +5 armor gives a +5 armor")]
    [TestCase("Great Dragon Gloves", 10, "Staff of Kundun", 5, 110, ExpectedResult = true, TestName = "A +5 weapon gives a +5 armor")]
    [TestCase("Knight Blade", 0, "Great Dragon Armor", 8, 126, ExpectedResult = false, TestName = "Armor never gives a +5 weapon")]
    [TestCase("Knight Blade", 0, "Staff of Kundun", 5, 110, ExpectedResult = true, TestName = "A +5 weapon gives a +5 weapon")]
    [TestCase("Knight Blade", 0, "Thunder Blade", 0, 105, ExpectedResult = false, TestName = "A +4 weapon never gives a +5 weapon")]
    [TestCase("Dark Phoenix Armor", 8, "Great Dragon Gloves", 10, 94, ExpectedResult = true, TestName = "Great Dragon gives Dark Phoenix")]
    [TestCase("Dark Phoenix Armor", 8, "Grand Soul Shield", 6, 74, ExpectedResult = true, TestName = "A shield counts as armor")]
    [TestCase("Dark Phoenix Armor", 8, "Elemental Shield", 6, 66, ExpectedResult = false, TestName = "The Elemental Shield isn't taken")]
    [TestCase("Dark Phoenix Armor", 8, "Dragon Shield", 6, 60, ExpectedResult = false, TestName = "The Dragon Shield isn't taken")]
    [TestCase("Dark Phoenix Armor", 8, "Storm Crow Armor", 8, 80, ExpectedResult = false, TestName = "A +3 armor never gives a +4 armor")]
    [TestCase("Elemental Shield", 6, "Divine Helm", 7, 85, ExpectedResult = true, TestName = "Armor gives the Elemental Shield")]
    [TestCase("Thunder Blade", 0, "Grand Soul Shield", 6, 74, ExpectedResult = false, TestName = "A shield never gives a weapon")]
    [TestCase("Crystal Sword", 0, "Storm Crow Armor", 8, 80, ExpectedResult = false, TestName = "Armor never gives a +3 weapon")]
    [TestCase("Crystal Sword", 0, "Bill of Balrog", 3, 63, ExpectedResult = true, TestName = "A +3 weapon gives a +3 weapon")]
    [TestCase("Storm Crow Armor", 8, "Dragon Armor", 8, 59, ExpectedResult = false, TestName = "Dragon never gives Storm Crow")]
    [TestCase("Dragon Armor", 8, "Dark Phoenix Armor", 8, 100, ExpectedResult = true, TestName = "Dark Phoenix still gives Dragon")]
    [TestCase("Legendary Staff", 5, "Dark Phoenix Armor", 8, 100, ExpectedResult = true, TestName = "Armor still gives a low weapon")]
    public bool ItemExchangeOfBoxOfKundunItems(string targetName, byte targetGroup, string inputName, byte inputGroup, byte inputDropLevel)
        => new ItemExchangeConfiguration().Accepts(
            new DataModelItemDefinition { Name = targetName, Group = targetGroup },
            new DataModelItemDefinition { Name = inputName, Group = inputGroup, DropLevel = inputDropLevel });

    /// <summary>
    /// Tests that window and chat command follow the rules of the Boxes of Kundun, and that the chat command keeps the higher items
    /// and the weapons as long as it can.
    /// </summary>
    [Test]
    public async Task ItemExchangeKeepsRulesOfBoxesOfKundunAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var inventory = player.Inventory!;
        var armor = new DataModelItemDefinition { Name = "Dark Phoenix Helm", Group = 7, Width = 1, Height = 1, Durability = 50, IsActive = true };
        var weapon = new DataModelItemDefinition { Name = "Thunder Blade", Group = 0, Width = 1, Height = 1, Durability = 50, IsActive = true };
        player.GameContext.Configuration.Items.Add(armor);
        player.GameContext.Configuration.Items.Add(weapon);
        var highArmor = await AddItemAsync(player, 94, true, 20, "Great Dragon Gloves", 10).ConfigureAwait(false);
        var sword = await AddItemAsync(player, 82, true, 22, "Sword of Destruction", 0).ConfigureAwait(false);
        var staff = await AddItemAsync(player, 90, true, 24, "Staff of Destruction", 5).ConfigureAwait(false);
        await AddItemAsync(player, 86, true, 26, "Dark Phoenix Gloves", 10).ConfigureAwait(false);
        await AddItemAsync(player, 85, true, 28, "Divine Boots", 11).ConfigureAwait(false);
        var lowArmor = await AddItemAsync(player, 80, true, 30, "Storm Crow Armor", 8).ConfigureAwait(false);
        var exchange = new ItemExchangeChatCommandPlugIn { Configuration = new ItemExchangeConfiguration() };
        var before = inventory.Items.ToList();

        await exchange.HandleCommandAsync(player, "/exchange thunder blade yes").ConfigureAwait(false);
        var window = exchange.Open(player);
        ushort IndexOf(ItemDefinition target) => (ushort)window.Targets.ToList().FindIndex(t => ReferenceEquals(t, target));
        Assert.That(await exchange.ConfirmAsync(player, window.Token, IndexOf(weapon), [22, 24, 20]).ConfigureAwait(false), Is.Null);
        window = exchange.Open(player);
        Assert.That(await exchange.ConfirmAsync(player, window.Token, IndexOf(armor), [26, 28, 30]).ConfigureAwait(false), Is.Null);
        Assert.That(inventory.Items, Is.EquivalentTo(before), "neither armor for a weapon, nor a lower item");

        await exchange.HandleCommandAsync(player, "/exchange dark phoenix helm yes").ConfigureAwait(false);
        Assert.That(inventory.Items.Count(i => i.Definition == armor), Is.EqualTo(1));
        Assert.That(inventory.Items.Count(), Is.EqualTo(4));
        Assert.That(inventory.Items, Does.Contain(highArmor).And.Contain(staff).And.Contain(lowArmor).And.Not.Contain(sword));

        var spear = await AddItemAsync(player, 92, true, 22, "Dragon Spear", 3).ConfigureAwait(false);
        var bow = await AddItemAsync(player, 104, true, 26, "Arrow Viper Bow", 4).ConfigureAwait(false);
        window = exchange.Open(player);
        Assert.That(await exchange.ConfirmAsync(player, window.Token, IndexOf(weapon), [22, 24, 26]).ConfigureAwait(false), Is.Not.Null);
        Assert.That(inventory.Items.Count(i => i.Definition == weapon), Is.EqualTo(1));
        Assert.That(inventory.Items, Does.Not.Contain(spear).And.Not.Contain(staff).And.Not.Contain(bow));
    }

    /// <summary>
    /// Tests that nothing is taken when the wanted item wouldn't find a place, although enough single slots get free,
    /// and that the exchange works as soon as there is a place, also when only the exchanged items themselves free it.
    /// </summary>
    /// <param name="itemsOfferPlace">If set to <c>true</c>, the exchanged items lie next to each other, so that they free a place of 2x2 slots.</param>
    /// <param name="byChat">If set to <c>true</c>, the chat command exchanges the items, otherwise the window.</param>
    [Test]
    public async Task ItemExchangeKeepsItemsWithoutPlaceForNewOneAsync([Values] bool itemsOfferPlace, [Values] bool byChat)
    {
        var first = InventoryConstants.LastEquippableItemSlotIndex + 1;
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var inventory = player.Inventory!;
        var target = new DataModelItemDefinition { Name = "Dragon Armor", Width = 2, Height = 2, Durability = 50, IsActive = true };
        player.GameContext.Configuration.Items.Add(target);
        int[] slots = itemsOfferPlace ? [first, first + 1, first + InventoryConstants.RowSize, first + InventoryConstants.RowSize + 1] : [first, first + 2, first + 4, first + 6];
        var items = new List<Item>();
        foreach (var slot in slots)
        {
            items.Add(await AddItemAsync(player, dropLevel: 50, excellent: true, (byte)slot).ConfigureAwait(false));
        }

        foreach (var slot in inventory.FreeSlots.ToList())
        {
            await AddItemAsync(player, dropLevel: 1, excellent: false, slot).ConfigureAwait(false);
        }

        var itemsBefore = inventory.Items.ToDictionary(i => i.ItemSlot);
        var plugIn = new ItemExchangeChatCommandPlugIn { Configuration = new ItemExchangeConfiguration { RequiredItems = 4 } };

        await ExchangeForFirstTargetAsync(plugIn, player, items, byChat).ConfigureAwait(false);

        if (itemsOfferPlace)
        {
            Assert.That(inventory.Items, Has.None.Matches<Item>(items.Contains));
            Assert.That(inventory.GetItem((byte)first)?.Definition, Is.SameAs(target));
            Assert.That(inventory.Items.Count(), Is.EqualTo(itemsBefore.Count - 3));
        }
        else
        {
            Assert.That(inventory.Items.ToDictionary(i => i.ItemSlot), Is.EqualTo(itemsBefore), "nothing was taken or moved");
            Assert.That(player.SelectedCharacter!.Inventory!.Items, Is.EquivalentTo(itemsBefore.Values));
            Assert.That(inventory.FreeSlots, Is.Empty);
        }
    }

    /// <summary>
    /// Tests that nothing is exchanged during a trade or crafting. Cancelling it restores the inventory of before, with
    /// the items which the exchange already deleted.
    /// </summary>
    /// <param name="byChat">If set to <c>true</c>, the chat command exchanges the items, otherwise the window.</param>
    [Test]
    public async Task ItemExchangeIsRefusedDuringTradeAsync([Values] bool byChat)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var inventory = player.Inventory!;
        var target = new DataModelItemDefinition { Name = "Dragon Armor", Width = 1, Height = 1, Durability = 50, IsActive = true };
        player.GameContext.Configuration.Items.Add(target);
        var items = new List<Item>();
        for (var i = 1; i <= 4; i++)
        {
            items.Add(await AddItemAsync(player, dropLevel: 50, excellent: true, (byte)(InventoryConstants.LastEquippableItemSlotIndex + i)).ConfigureAwait(false));
        }

        var plugIn = new ItemExchangeChatCommandPlugIn { Configuration = new ItemExchangeConfiguration { RequiredItems = 4 } };
        player.BackupInventory = new BackupItemStorage(inventory.ItemStorage);

        await ExchangeForFirstTargetAsync(plugIn, player, items, byChat).ConfigureAwait(false);
        Assert.That(inventory.Items, Is.EquivalentTo(items));

        player.BackupInventory = null;
        await ExchangeForFirstTargetAsync(plugIn, player, items, byChat).ConfigureAwait(false);
        Assert.That(inventory.Items.Select(i => i.Definition), Is.EqualTo(new[] { target }));
    }

    /// <summary>
    /// Tests that the new item of the exchange gets at least one excellent option and never more than three.
    /// </summary>
    [Test]
    public void ItemExchangeAddsOptions()
    {
        var excellentOptions = Enumerable.Range(0, 6).Select(_ => new IncreasableItemOption { OptionType = ItemOptionTypes.Excellent }).ToList();
        var optionDefinition = new Mock<ItemOptionDefinition>();
        optionDefinition.Setup(d => d.PossibleOptions).Returns(excellentOptions);
        var definition = new Mock<ItemDefinition>();
        definition.SetupAllProperties();
        definition.Setup(d => d.PossibleItemOptions).Returns([optionDefinition.Object]);
        var configuration = new ItemExchangeConfiguration { ThreeOptionsChance = 100 };

        for (var i = 0; i < 20; i++)
        {
            var item = CreateItem(definition.Object);
            ItemExchangeChatCommandPlugIn.AddRandomOptions(item, configuration, () => new ItemOptionLink());
            Assert.That(item.ItemOptions.Count(o => object.Equals(o.ItemOption?.OptionType, ItemOptionTypes.Excellent)), Is.EqualTo(3));
        }

        configuration = new ItemExchangeConfiguration { TwoOptionsChance = 0, ThreeOptionsChance = 0 };
        var single = CreateItem(definition.Object);
        ItemExchangeChatCommandPlugIn.AddRandomOptions(single, configuration, () => new ItemOptionLink());
        Assert.That(single.ItemOptions.Count(o => object.Equals(o.ItemOption?.OptionType, ItemOptionTypes.Excellent)), Is.EqualTo(1));
    }

    /// <summary>
    /// Tests that the teams of the Team vs Team are balanced by strength, and the winner and its MVP are determined by the kills.
    /// </summary>
    [Test]
    public async Task TeamVsTeamTeamsAndWinnerAsync()
    {
        var first = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        first.GameContext.Configuration.MaximumLevel = 400;
        var players = new List<Player> { first };
        for (var i = 1; i < 4; i++)
        {
            players.Add(await PlayerTestHelper.CreatePlayerAsync(first.GameContext).ConfigureAwait(false));
        }

        players[0].Attributes![Stats.Level] = 400;
        players[1].Attributes![Stats.Level] = 300;
        players[2].Attributes![Stats.Level] = 200;
        players[3].Attributes![Stats.Level] = 100;

        var teams = TeamVsTeamPlugIn.SplitIntoTeams(players);

        Assert.That(teams.Values.Count(t => t == 0), Is.EqualTo(2));
        Assert.That(teams[players[0]], Is.Not.EqualTo(teams[players[1]]), "the two strongest are in different teams");

        var winningTeam = teams[players[1]];
        var kills = new Dictionary<Player, int> { [players[0]] = 3, [players[1]] = 2 };
        foreach (var player in players.Where(p => teams[p] == winningTeam && p != players[1]))
        {
            kills[player] = 4;
        }

        var result = TeamVsTeamPlugIn.DetermineWinner(teams, kills);
        Assert.That(result?.Team, Is.EqualTo(winningTeam));
        Assert.That(teams[result!.Value.MostValuablePlayer!], Is.EqualTo(winningTeam));
        Assert.That(kills[result.Value.MostValuablePlayer!], Is.EqualTo(4));

        Assert.That(TeamVsTeamPlugIn.DetermineWinner(teams, new Dictionary<Player, int>()), Is.Null, "draw");

        var bestWinner = result.Value.MostValuablePlayer;
        var withoutBest = TeamVsTeamPlugIn.DetermineWinner(teams, kills, p => p != bestWinner);
        Assert.That(withoutBest?.Team, Is.EqualTo(winningTeam), "the kills of a player who left still count for the team");
        Assert.That(withoutBest!.Value.MostValuablePlayer, Is.Not.Null.And.Not.EqualTo(bestWinner), "a player who left can't be the best player");
        Assert.That(teams[withoutBest.Value.MostValuablePlayer!], Is.EqualTo(winningTeam));
        Assert.That(TeamVsTeamPlugIn.DetermineWinner(teams, kills, _ => false)?.MostValuablePlayer, Is.Null);
    }

    /// <summary>
    /// Tests that the best player (MVP) of the winning Team vs Team team gets three silver medals into the inventory,
    /// the other members one, and that the wins are counted.
    /// </summary>
    [Test]
    public async Task TeamVsTeamWinnersGetSilverMedalsAsync()
    {
        var mostValuablePlayer = await CreatePlayerAsync(MedalStats.All.Concat(TeamVsTeamStats.All)).ConfigureAwait(false);
        var teamMate = await CreatePlayerAsync(MedalStats.All.Concat(TeamVsTeamStats.All)).ConfigureAwait(false);
        foreach (var player in new[] { mostValuablePlayer, teamMate })
        {
            var boxOfLuck = new Mock<ItemDefinition>();
            boxOfLuck.SetupAllProperties();
            boxOfLuck.Setup(d => d.PossibleItemOptions).Returns(new List<ItemOptionDefinition>());
            boxOfLuck.Setup(d => d.PossibleItemSetGroups).Returns(new List<ItemSetGroup>());
            boxOfLuck.Object.Group = MedalItems.Group;
            boxOfLuck.Object.Number = MedalItems.Number;
            boxOfLuck.Object.Width = 1;
            boxOfLuck.Object.Height = 1;
            boxOfLuck.Object.Durability = 1;
            player.GameContext.Configuration.Items.Add(boxOfLuck.Object);
        }

        var configuration = TeamVsTeamConfiguration.Default;
        await TeamVsTeamPlugIn.AwardWinnerAsync(mostValuablePlayer, true, configuration).ConfigureAwait(false);
        await TeamVsTeamPlugIn.AwardWinnerAsync(teamMate, false, configuration).ConfigureAwait(false);

        Assert.That(MedalItems.CountSilver(mostValuablePlayer), Is.EqualTo(3));
        Assert.That(mostValuablePlayer.Attributes![TeamVsTeamStats.Wins], Is.EqualTo(1));
        Assert.That(mostValuablePlayer.Attributes[TeamVsTeamStats.MostValuablePlayer], Is.EqualTo(1));
        Assert.That(MedalItems.CountSilver(teamMate), Is.EqualTo(1));
        Assert.That(teamMate.Attributes![TeamVsTeamStats.Wins], Is.EqualTo(1));
        Assert.That(teamMate.Attributes[TeamVsTeamStats.MostValuablePlayer], Is.EqualTo(0));
    }

    /// <summary>
    /// Tests that the teams of a running Team vs Team only matter on the battle map:
    /// there, kills of the other team are exempted from the player killer penalty and the own team can't be attacked.
    /// </summary>
    [Test]
    public async Task TeamVsTeamOnlyAppliesOnBattleMapAsync()
    {
        var first = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var teamMate = await PlayerTestHelper.CreatePlayerAsync(first.GameContext).ConfigureAwait(false);
        var enemy = await PlayerTestHelper.CreatePlayerAsync(first.GameContext).ConfigureAwait(false);
        var mapNumber = first.CurrentMap!.Definition.Number;
        var plugIn = new TeamVsTeamPlugIn { Configuration = new TeamVsTeamConfiguration { MapNumber = mapNumber } };
        var state = plugIn.GetState(first.GameContext);
        state.State = MUnique.OpenMU.GameLogic.PlugIns.PeriodicTasks.PeriodicTaskState.Started;
        state.Teams[first] = 0;
        state.Teams[teamMate] = 0;
        state.Teams[enemy] = 1;

        Assert.That(IsExempted(plugIn, first, enemy), Is.True, "enemy on the battle map");
        Assert.That(IsExempted(plugIn, first, teamMate), Is.False, "team mate");
        Assert.That(IsAttackCancelled(plugIn, first, teamMate), Is.True, "team mate on the battle map");
        Assert.That(IsAttackCancelled(plugIn, first, enemy), Is.False, "enemy");

        plugIn.Configuration.MapNumber = (short)(mapNumber + 1);
        Assert.That(IsExempted(plugIn, first, enemy), Is.False, "enemy on another map");
        Assert.That(IsAttackCancelled(plugIn, first, teamMate), Is.False, "team mate on another map");

        static bool IsExempted(TeamVsTeamPlugIn plugIn, Player attacker, Player defender)
        {
            var args = new MUnique.OpenMU.GameLogic.PlugIns.PlayerKillPenaltyExemptionArgs();
            plugIn.CheckExemption(attacker, defender, args);
            return args.IsExempted;
        }

        static bool IsAttackCancelled(TeamVsTeamPlugIn plugIn, Player attacker, Player defender)
        {
            var args = new System.ComponentModel.CancelEventArgs();
            plugIn.CheckAttack(attacker, defender, args);
            return args.Cancel;
        }
    }

    /// <summary>
    /// Tests that a won duel gives prestige, but not endlessly against the same loser.
    /// </summary>
    [Test]
    public async Task DuelVictoryGivesPrestigeAsync()
    {
        var winner = await CreatePlayerAsync(PvpStats.All).ConfigureAwait(false);
        var loser = await PlayerTestHelper.CreatePlayerAsync(winner.GameContext).ConfigureAwait(false);
        loser.Attributes![Stats.Level] = 100;
        var plugIn = new PvpSpotsPlugIn { Configuration = new PvpSpotsConfiguration { MaximumKillsOfSameVictim = 2 } };

        for (var i = 0; i < 4; i++)
        {
            await plugIn.DuelWonAsync(winner, loser).ConfigureAwait(false);
        }

        Assert.That(winner.Attributes![PvpStats.WeeklyPrestige], Is.EqualTo(20));
        Assert.That(winner.Attributes[PvpStats.TotalPrestige], Is.EqualTo(20));

        var lowLevelLoser = await PlayerTestHelper.CreatePlayerAsync(winner.GameContext).ConfigureAwait(false);
        lowLevelLoser.Attributes![Stats.Level] = plugIn.Configuration.MinimumVictimLevel - 1;
        await plugIn.DuelWonAsync(winner, lowLevelLoser).ConfigureAwait(false);
        Assert.That(winner.Attributes[PvpStats.WeeklyPrestige], Is.EqualTo(20), "a low level loser gives no prestige");
    }

    private static void Hunt(HuntingPointsPlugIn plugIn, Player player, HuntingPointsConfiguration configuration, DateTime from, int minutes)
    {
        for (var minute = 0; minute <= minutes; minute++)
        {
            plugIn.AddHuntingTime(player, player.Attributes!, configuration, from.AddMinutes(minute));
        }
    }

    /// <summary>
    /// Tests that the configured classes are unlocked for the account before the character list is shown,
    /// only once, and only if they are active and can get created.
    /// </summary>
    [Test]
    public async Task UnlockedCharacterClassesAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var classes = player.GameContext.Configuration.CharacterClasses;
        var magicGladiator = new CharacterClass { Number = 12, IsActive = true, CanGetCreated = true, CreationAllowedFlag = 4 };
        var darkLord = new CharacterClass { Number = 16, IsActive = false, CanGetCreated = true, CreationAllowedFlag = 2 };
        classes.Add(magicGladiator);
        classes.Add(darkLord);
        var plugIn = new UnlockedCharacterClassesPlugIn
        {
            Configuration = new UnlockedCharacterClassesConfiguration { ClassNumbers = { 16 } },
        };

        plugIn.CharacterListRequesting(player);
        plugIn.CharacterListRequesting(player);

        Assert.That(player.Account!.UnlockedCharacterClasses, Is.EquivalentTo(new[] { magicGladiator }));
    }

    private static async ValueTask<Player> CreatePlayerAsync(IEnumerable<MUnique.OpenMU.AttributeSystem.AttributeDefinition> attributes)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        foreach (var attribute in attributes)
        {
            player.Attributes!.TryAddStatAttribute(new MUnique.OpenMU.AttributeSystem.StatAttribute(attribute, 0));
        }

        return player;
    }

    private static async ValueTask ExchangeForFirstTargetAsync(ItemExchangeChatCommandPlugIn plugIn, Player player, List<Item> items, bool byChat)
    {
        if (byChat)
        {
            await plugIn.HandleCommandAsync(player, "/exchange Dragon Armor yes").ConfigureAwait(false);
            return;
        }

        await plugIn.ConfirmAsync(player, plugIn.Open(player).Token, 0, items.Select(i => i.ItemSlot).ToArray()).ConfigureAwait(false);
    }

    private static async ValueTask<Item> AddItemAsync(Player player, byte dropLevel, bool excellent, byte slot, string? name = null, byte group = 0)
    {
        var definition = new Mock<ItemDefinition>();
        definition.SetupAllProperties();
        definition.Setup(d => d.PossibleItemOptions).Returns(new List<ItemOptionDefinition>());
        definition.Object.DropLevel = dropLevel;
        definition.Object.Group = group;
        if (name is not null)
        {
            definition.Object.Name = name;
        }

        definition.Object.Width = 1;
        definition.Object.Height = 1;
        var item = CreateItem(definition.Object);
        if (excellent)
        {
            item.ItemOptions.Add(new ItemOptionLink { ItemOption = new IncreasableItemOption { OptionType = ItemOptionTypes.Excellent } });
        }

        await player.Inventory!.AddItemAsync(slot, item).ConfigureAwait(false);
        return item;
    }

    private static Item CreateItem(ItemDefinition definition)
    {
        var itemMock = new Mock<Item>();
        itemMock.SetupAllProperties();
        itemMock.Setup(i => i.ItemOptions).Returns(new List<ItemOptionLink>());
        itemMock.Setup(i => i.ItemSetGroups).Returns(new List<ItemOfItemSet>());
        var item = itemMock.Object;
        item.Definition = definition;
        return item;
    }
}
