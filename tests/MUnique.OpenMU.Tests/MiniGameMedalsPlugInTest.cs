// <copyright file="MiniGameMedalsPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.MiniGames.Medals;
using MUnique.OpenMU.GameLogic.Views.Inventory;

/// <summary>
/// Tests the medal calculation of the <see cref="MiniGameMedalsPlugIn"/>.
/// </summary>
[TestFixture]
public class MiniGameMedalsPlugInTest
{
    private readonly MiniGameMedalsConfiguration _configuration = new();
    private List<Player> _players = null!;

    /// <summary>
    /// Creates five players.
    /// </summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        var first = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        this._players = [first];
        for (var i = 1; i < 5; i++)
        {
            this._players.Add(await PlayerTestHelper.CreatePlayerAsync(first.GameContext).ConfigureAwait(false));
        }

        for (var i = 0; i < this._players.Count; i++)
        {
            this._players[i].SelectedCharacter!.Name = $"Player{i}";
        }
    }

    /// <summary>
    /// Tests that in the Devil Square the 1st place gets four silver medals, the 2nd and 3rd place two,
    /// and a player with at least 50 kills an additional silver medal.
    /// </summary>
    [Test]
    public void DevilSquareMedals()
    {
        var kills = new Dictionary<string, int> { ["Player0"] = 80, ["Player4"] = 50, ["Player3"] = 49 };

        var medals = MiniGameMedalsPlugIn.CalculateMedals(MiniGameType.DevilSquare, this._players, null, this._players, kills, this._configuration);

        Assert.That(medals[this._players[0]], Is.EqualTo(5));
        Assert.That(medals[this._players[1]], Is.EqualTo(2));
        Assert.That(medals[this._players[2]], Is.EqualTo(2));
        Assert.That(medals.ContainsKey(this._players[3]), Is.False);
        Assert.That(medals[this._players[4]], Is.EqualTo(1));
    }

    /// <summary>
    /// Tests that in the Blood Castle the winner gets three silver medals and the other members of its party one.
    /// </summary>
    [Test]
    public void BloodCastleMedals()
    {
        var party = new Party(new PartyManager(5, new NullLogger<Party>()), 5, new NullLogger<Party>());
        this._players[1].Party = party;
        this._players[2].Party = party;

        var medals = MiniGameMedalsPlugIn.CalculateMedals(MiniGameType.BloodCastle, this._players, this._players[1], this._players, new Dictionary<string, int>(), this._configuration);

        Assert.That(medals[this._players[1]], Is.EqualTo(3));
        Assert.That(medals[this._players[2]], Is.EqualTo(1));
        Assert.That(medals, Has.Count.EqualTo(2));
    }

    /// <summary>
    /// Tests that a Blood Castle without a winner gives no medals for the ranking.
    /// </summary>
    [Test]
    public void BloodCastleWithoutWinnerGivesNoMedals()
    {
        var medals = MiniGameMedalsPlugIn.CalculateMedals(MiniGameType.BloodCastle, this._players, null, this._players, new Dictionary<string, int>(), this._configuration);
        Assert.That(medals, Is.Empty);
    }

    /// <summary>
    /// Tests that a reward of zero silver medals gives the player no entry.
    /// </summary>
    [Test]
    public void ZeroMedalsAreLeftOut()
    {
        var configuration = new MiniGameMedalsConfiguration { DevilSquareWinnerSilverMedals = 0, KillsForSilverMedal = 0 };

        var medals = MiniGameMedalsPlugIn.CalculateMedals(MiniGameType.DevilSquare, this._players, null, this._players, new Dictionary<string, int>(), configuration);

        Assert.That(medals.Keys, Is.EquivalentTo(new[] { this._players[1], this._players[2] }));
    }

    /// <summary>
    /// Tests that in the Chaos Castle only the winner gets three silver medals.
    /// </summary>
    [Test]
    public void ChaosCastleMedals()
    {
        this._players[3].IsAlive = true;

        var medals = MiniGameMedalsPlugIn.CalculateMedals(MiniGameType.ChaosCastle, this._players, this._players[3], this._players, new Dictionary<string, int>(), this._configuration);

        Assert.That(medals[this._players[3]], Is.EqualTo(3));
        Assert.That(medals, Has.Count.EqualTo(1));
        Assert.That(MiniGameMedalsPlugIn.CalculateMedals(MiniGameType.ChaosCastle, this._players, null, this._players, new Dictionary<string, int>(), this._configuration), Is.Empty);
    }

    /// <summary>
    /// Tests that the winner of the Chaos Castle gets no silver medals when it's dead, e.g. when the last player fell off.
    /// </summary>
    [Test]
    public void DeadChaosCastleWinnerGetsNoMedals()
    {
        this._players[3].IsAlive = false;

        var medals = MiniGameMedalsPlugIn.CalculateMedals(MiniGameType.ChaosCastle, this._players, this._players[3], this._players, new Dictionary<string, int>(), this._configuration);

        Assert.That(medals, Is.Empty);
        Assert.That(MiniGameMedalsPlugIn.GetWinner(MiniGameType.ChaosCastle, this._players, this._players[3]), Is.Null);
    }

    /// <summary>
    /// Tests that the winner of the Chaos Castle gets its silver medals, but no win of the Devil Square or the Blood Castle.
    /// </summary>
    [Test]
    public async Task ChaosCastleWinCountsNoOtherWinAsync()
    {
        var player = await CreateMedalPlayerAsync().ConfigureAwait(false);

        await MiniGameMedalsPlugIn.AwardAsync(player, MiniGameType.ChaosCastle, 3, true).ConfigureAwait(false);

        Assert.That(MedalItems.CountSilver(player), Is.EqualTo(3));
        Assert.That(player.Attributes![MedalStats.DevilSquareWins], Is.EqualTo(0));
        Assert.That(player.Attributes[MedalStats.BloodCastleWins], Is.EqualTo(0));
    }

    /// <summary>
    /// Tests that the silver medals are put into the inventory as items, and that the winner gets a win.
    /// </summary>
    [Test]
    public async Task MedalsArePutIntoTheInventoryAsync()
    {
        var player = await CreateMedalPlayerAsync().ConfigureAwait(false);

        await MiniGameMedalsPlugIn.AwardAsync(player, MiniGameType.DevilSquare, 4, true).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items.Single(MedalItems.IsSilverMedal).Durability, Is.EqualTo(4));
        Assert.That(player.Attributes![MedalStats.SilverMedals], Is.EqualTo(0));
        Assert.That(player.Attributes[MedalStats.DevilSquareWins], Is.EqualTo(1));
        Assert.That(player.Attributes[MedalStats.BloodCastleWins], Is.EqualTo(0));
    }

    /// <summary>
    /// Tests that new silver medals are added to the stack which is already in the inventory, and that the client is told its new size.
    /// </summary>
    [Test]
    public async Task MedalsAreAddedToTheStackAsync()
    {
        var player = await CreateMedalPlayerAsync().ConfigureAwait(false);
        await MiniGameMedalsPlugIn.AwardAsync(player, MiniGameType.DevilSquare, 4, true).ConfigureAwait(false);
        var stack = player.Inventory!.Items.Single(MedalItems.IsSilverMedal);

        await MiniGameMedalsPlugIn.AwardAsync(player, MiniGameType.BloodCastle, 3, true).ConfigureAwait(false);

        Assert.That(player.Inventory.Items.Single(MedalItems.IsSilverMedal), Is.SameAs(stack));
        Assert.That(stack.Durability, Is.EqualTo(7));
        Assert.That(MedalItems.CountSilver(player), Is.EqualTo(7));
        Assert.That(player.Attributes![MedalStats.SilverMedals], Is.EqualTo(0));
        Mock.Get(player.ViewPlugIns.GetPlugIn<IItemDurabilityChangedPlugIn>()!).Verify(p => p.ItemDurabilityChangedAsync(stack, false), Times.Once);
    }

    /// <summary>
    /// Tests that a full stack takes no more medals: the rest becomes a new stack, and no medal is lost.
    /// </summary>
    [Test]
    public async Task FullStackStartsNewStackAsync()
    {
        var player = await CreateMedalPlayerAsync().ConfigureAwait(false);
        await MedalItems.AwardSilverAsync(player, 253).ConfigureAwait(false);

        await MedalItems.AwardSilverAsync(player, 5).ConfigureAwait(false);
        await MedalItems.AwardSilverAsync(player, 600).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items.Where(MedalItems.IsSilverMedal).Select(i => i.Durability), Is.EquivalentTo(new[] { 255, 255, 255, 93 }));
        Assert.That(MedalItems.CountSilver(player), Is.EqualTo(858));
        Assert.That(player.Attributes![MedalStats.SilverMedals], Is.EqualTo(0));
    }

    /// <summary>
    /// Tests that medals are added to a stack even when the inventory has no free space.
    /// </summary>
    [Test]
    public async Task MedalsAreAddedToTheStackOfFullInventoryAsync()
    {
        var player = await CreateMedalPlayerAsync().ConfigureAwait(false);
        await MedalItems.AwardSilverAsync(player, 1).ConfigureAwait(false);
        var filler = CreateDefinition(0, 1);
        for (var i = 0; i < 500 && await player.Inventory!.AddItemAsync(CreateItem(player, filler)).ConfigureAwait(false); i++)
        {
            // Fills the inventory.
        }

        await MedalItems.AwardSilverAsync(player, 3).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items.Single(MedalItems.IsSilverMedal).Durability, Is.EqualTo(4));
        Assert.That(player.Attributes![MedalStats.SilverMedals], Is.EqualTo(0));
    }

    /// <summary>
    /// Tests that medals which are awarded while the player trades or crafts are added to the character, because the
    /// inventory of before may be restored.
    /// </summary>
    [Test]
    public async Task MedalsDuringTradeAreAddedToTheCharacterAsync()
    {
        var player = await CreateMedalPlayerAsync().ConfigureAwait(false);
        await MedalItems.AwardSilverAsync(player, 1).ConfigureAwait(false);
        player.BackupInventory = new BackupItemStorage(player.Inventory!.ItemStorage);

        await MedalItems.AwardSilverAsync(player, 3).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items.Single(MedalItems.IsSilverMedal).Durability, Is.EqualTo(1));
        Assert.That(player.Attributes![MedalStats.SilverMedals], Is.EqualTo(3));

        player.BackupInventory = null;
        await MedalItems.AwardSilverAsync(player, 5).ConfigureAwait(false);

        Assert.That(player.Inventory!.Items.Single(MedalItems.IsSilverMedal).Durability, Is.EqualTo(6));
        Assert.That(player.Attributes![MedalStats.SilverMedals], Is.EqualTo(3));
    }

    /// <summary>
    /// Tests that only the Silver Medal stacks. The other levels of the same item are boxes which are opened by dropping them,
    /// so a stack of them would be opened just once.
    /// </summary>
    /// <param name="level">The level of the Box of Luck.</param>
    [Test]
    public void OnlyTheSilverMedalStacks([Range(0, 15)] int level)
    {
        var definition = CreateDefinition(MedalItems.Group, MedalItems.Number);
        Item Create(byte itemLevel, double pieces) => new() { Definition = definition, Level = itemLevel, Durability = pieces };
        var isMedal = level == MedalItems.SilverMedalLevel;

        Assert.That(Create((byte)level, 1).IsStackable(), Is.EqualTo(isMedal));
        Assert.That(Create((byte)level, 254).CanCompletelyStackOn(Create((byte)level, 1)), Is.EqualTo(isMedal));
        Assert.That(Create((byte)level, 1).CanPartiallyStackOn(Create((byte)level, 0.5)), Is.EqualTo(isMedal));
        Assert.That(Create((byte)level, 254).CanCompletelyStackOn(Create((byte)level, 2)), Is.False);
        Assert.That(Create((byte)level, 1).CanPartiallyStackOn(Create((byte)level, 255)), Is.False);
        Assert.That(Create((byte)level, 1).CanCompletelyStackOn(Create((byte)(level + 1), 1)), Is.False);
        Assert.That(Create((byte)(level + 1), 1).CanCompletelyStackOn(Create((byte)level, 1)), Is.False);
    }

    /// <summary>
    /// Tests that the silver medals which don't fit into the inventory are added to the silver medals of the character.
    /// </summary>
    [Test]
    public async Task MedalsWhichDontFitAreAddedToTheCharacterAsync()
    {
        var player = await CreateMedalPlayerAsync().ConfigureAwait(false);
        var filler = CreateDefinition(0, 1);
        for (var i = 0; i < 500 && await player.Inventory!.AddItemAsync(CreateItem(player, filler)).ConfigureAwait(false); i++)
        {
            // Fills the inventory.
        }

        await player.Inventory!.RemoveItemAsync(player.Inventory.Items.Last(i => i.Definition == filler)).ConfigureAwait(false);

        // One slot is free, which takes one stack.
        await MiniGameMedalsPlugIn.AwardAsync(player, MiniGameType.BloodCastle, 257, false).ConfigureAwait(false);

        Assert.That(player.Inventory.Items.Single(MedalItems.IsSilverMedal).Durability, Is.EqualTo(255));
        Assert.That(player.Attributes![MedalStats.SilverMedals], Is.EqualTo(2));
        Assert.That(player.Attributes[MedalStats.BloodCastleWins], Is.EqualTo(0));
    }

    /// <summary>
    /// Tests that the winner, which counts as a win, is the 1st place of the Devil Square and the winner of the Blood Castle.
    /// </summary>
    [Test]
    public void Winner()
    {
        Assert.That(MiniGameMedalsPlugIn.GetWinner(MiniGameType.DevilSquare, this._players, null), Is.SameAs(this._players[0]));
        Assert.That(MiniGameMedalsPlugIn.GetWinner(MiniGameType.DevilSquare, [], null), Is.Null);
        Assert.That(MiniGameMedalsPlugIn.GetWinner(MiniGameType.BloodCastle, this._players, this._players[2]), Is.SameAs(this._players[2]));
        Assert.That(MiniGameMedalsPlugIn.GetWinner(MiniGameType.BloodCastle, this._players, null), Is.Null);
        this._players[4].IsAlive = true;
        Assert.That(MiniGameMedalsPlugIn.GetWinner(MiniGameType.ChaosCastle, this._players, this._players[4]), Is.SameAs(this._players[4]));
    }

    private static async ValueTask<Player> CreateMedalPlayerAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        foreach (var attribute in MedalStats.All)
        {
            player.Attributes!.TryAddStatAttribute(new StatAttribute(attribute, 0));
        }

        player.GameContext.Configuration.Items.Add(CreateDefinition(MedalItems.Group, MedalItems.Number));
        return player;
    }

    private static ItemDefinition CreateDefinition(byte group, short number)
    {
        var definition = new Mock<ItemDefinition>();
        definition.SetupAllProperties();
        definition.Setup(d => d.PossibleItemOptions).Returns(new List<ItemOptionDefinition>());
        definition.Setup(d => d.PossibleItemSetGroups).Returns(new List<ItemSetGroup>());
        definition.Object.Group = group;
        definition.Object.Number = number;
        definition.Object.Width = 1;
        definition.Object.Height = 1;
        definition.Object.Durability = 1;
        definition.Object.MaximumItemLevel = 15;
        return definition.Object;
    }

    private static Item CreateItem(Player player, ItemDefinition definition)
    {
        var item = player.PersistenceContext.CreateNew<Item>();
        item.Definition = definition;
        item.Durability = 1;
        return item;
    }
}
