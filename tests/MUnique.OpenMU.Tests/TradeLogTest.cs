// <copyright file="TradeLogTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.IO;
using System.Text.Json;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Items;
using MUnique.OpenMU.GameLogic.PlayerActions.PlayerStore;
using MUnique.OpenMU.GameLogic.PlayerActions.Trade;
using MUnique.OpenMU.GameLogic.PlayerShopCurrencies;
using MUnique.OpenMU.GameLogic.TradeLog;
using MUnique.OpenMU.GameLogic.Views.Trade;
using MUnique.OpenMU.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests for the <see cref="TradeLogPlugIn"/>.
/// </summary>
[TestFixture]
public class TradeLogTest
{
    private readonly ItemDefinition _jewel = new BasicModel.ItemDefinition { Number = 13, Group = 14, Width = 1, Height = 1, Durability = 1, Name = "Jewel of Bless" };
    private readonly ItemDefinition _medal = new BasicModel.ItemDefinition { Number = 100, Group = 14, Width = 1, Height = 1, Durability = 255, Name = "Silver Medal" };
    private readonly ItemDefinition _armor = new BasicModel.ItemDefinition { Number = 1, Group = 8, Width = 2, Height = 2, Durability = 50, Name = "Dragon Armor", ItemSlot = new BasicModel.ItemSlotType() };
    private string _directory = null!;
    private IGameContext _game = null!;

    /// <summary>Creates a game context with an own directory for the log.</summary>
    [SetUp]
    public void SetUp()
    {
        this._directory = Path.Combine(Path.GetTempPath(), "openmu-trade-log-" + Guid.NewGuid().ToString("N"));
        this._game = GameContextTestHelper.CreateGameContext(
        [
            new PlugInConfiguration
            {
                TypeId = typeof(TradeLogPlugIn).GUID,
                IsActive = true,
                CustomConfiguration = JsonSerializer.Serialize(new TradeLogConfiguration { DirectoryPath = this._directory }),
            },
            new PlugInConfiguration { TypeId = typeof(PlayerShopCurrenciesFeaturePlugIn).GUID, IsActive = false },
        ]);
        this._game.ServerTimeZone = TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(4), null, null);
    }

    /// <summary>Deletes the files.</summary>
    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(this._directory))
        {
            Directory.Delete(this._directory, true);
        }
    }

    /// <summary>A finished trade is one line with both players and everything they gave.</summary>
    [Test]
    public async Task TradeIsLoggedAsync()
    {
        var (knight, elf) = await this.CreatePlayersAsync().ConfigureAwait(false);
        var armor = await AddItemAsync(knight, 20, this._armor, 11).ConfigureAwait(false);
        await AddItemAsync(knight, 30, this._medal, 0, 5).ConfigureAwait(false);
        await AddItemAsync(elf, 20, this._jewel).ConfigureAwait(false);
        await AddItemAsync(elf, 21, this._jewel).ConfigureAwait(false);
        knight.TryAddMoney(2_000_000);

        await OpenTradeAsync(knight, elf).ConfigureAwait(false);
        var move = new MoveItemAction();
        await move.MoveItemAsync(knight, 20, Storages.Inventory, 0, Storages.Trade).ConfigureAwait(false);
        await move.MoveItemAsync(knight, 30, Storages.Inventory, 2, Storages.Trade).ConfigureAwait(false);
        await move.MoveItemAsync(elf, 20, Storages.Inventory, 0, Storages.Trade).ConfigureAwait(false);
        await move.MoveItemAsync(elf, 21, Storages.Inventory, 1, Storages.Trade).ConfigureAwait(false);
        await new TradeMoneyAction().TradeMoneyAsync(knight, 1_500_000).ConfigureAwait(false);
        await FinishTradeAsync(knight, elf).ConfigureAwait(false);

        Assert.That(elf.Money, Is.EqualTo(1_500_000));
        var line = this.ReadLines().Single();
        Assert.That(line, Does.Match(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3} \+04:00 \[Trade\] "));
        Assert.That(line, Does.Contain($"] Knight (account knight01) gave Dragon Armor+11 [{armor.Id}], Silver Medal (5 pieces), 1,500,000 zen | Elf (account elf01) gave 2 x Jewel of Bless | server "));
    }

    /// <summary>A trade without items is logged with its zen, and shows that the other player gave nothing.</summary>
    [Test]
    public async Task TradeOfMoneyOnlyIsLoggedAsync()
    {
        var (knight, elf) = await this.CreatePlayersAsync().ConfigureAwait(false);
        elf.TryAddMoney(10_000);

        await OpenTradeAsync(knight, elf).ConfigureAwait(false);
        await new TradeMoneyAction().TradeMoneyAsync(elf, 7_000).ConfigureAwait(false);
        await FinishTradeAsync(knight, elf).ConfigureAwait(false);

        Assert.That(this.ReadLines().Single(), Does.Contain("[Trade] Knight (account knight01) gave nothing | Elf (account elf01) gave 7,000 zen | "));
    }

    /// <summary>A cancelled trade isn't logged.</summary>
    [Test]
    public async Task CancelledTradeIsNotLoggedAsync()
    {
        var (knight, elf) = await this.CreatePlayersAsync().ConfigureAwait(false);
        await OpenTradeAsync(knight, elf).ConfigureAwait(false);

        await new TradeCancelAction().CancelTradeAsync(knight).ConfigureAwait(false);

        Assert.That(this.ReadLines(), Is.Empty);
    }

    /// <summary>A sale in a personal store is logged with its price in zen or in jewels.</summary>
    /// <param name="isPriceInJewels">If set to <c>true</c>, the price is in jewels.</param>
    /// <param name="expected">The expected text about the buyer.</param>
    [TestCase(false, "Elf (account elf01) gave 3,000,000 zen | ")]
    [TestCase(true, "Elf (account elf01) gave 2 x Jewel of Bless | ")]
    public async Task StoreSaleIsLoggedAsync(bool isPriceInJewels, string expected)
    {
        this._game.Configuration.Items.Add(this._jewel);
        var currencies = new PlayerShopCurrenciesConfiguration();
        currencies.PriceItems.Add(this._jewel);
        this._game.FeaturePlugIns.AddPlugIn(new PlayerShopCurrenciesFeaturePlugIn { Configuration = currencies }, true);
        var (knight, elf) = await this.CreatePlayersAsync().ConfigureAwait(false);
        elf.TryAddMoney(3_000_000);
        await AddItemAsync(elf, 20, this._jewel).ConfigureAwait(false);
        await AddItemAsync(elf, 21, this._jewel).ConfigureAwait(false);
        var armor = new BasicModel.Item { Id = Guid.NewGuid(), Definition = this._armor, Durability = 50, Level = 7 };
        armor.SetStorePrice(isPriceInJewels ? new ShopPrice(2, this._jewel) : new ShopPrice(3_000_000));
        Assert.That(await knight.ShopStorage!.AddItemAsync(InventoryConstants.FirstStoreItemSlotIndex, armor).ConfigureAwait(false), Is.True);
        knight.ShopStorage!.StoreOpen = true;

        await new BuyRequestAction().BuyItemAsync(elf, knight, InventoryConstants.FirstStoreItemSlotIndex).ConfigureAwait(false);

        Assert.That(elf.Inventory!.Items, Does.Contain(armor));
        Assert.That(this.ReadLines().Single(), Does.Contain($"[Store] Knight (account knight01) gave Dragon Armor+7 [{armor.Id}] | {expected}"));
    }

    /// <summary>Files which are too old are deleted, other files of the directory are kept.</summary>
    [Test]
    public async Task OldFilesAreDeletedAsync()
    {
        var plugIn = new TradeLogPlugIn { Configuration = new TradeLogConfiguration { DirectoryPath = this._directory, DaysToKeep = 2 } };
        var today = new DateOnly(2027, 1, 1);
        Directory.CreateDirectory(this._directory);
        await File.WriteAllTextAsync(Path.Combine(this._directory, "log20200101.txt"), "server log").ConfigureAwait(false);
        for (var day = today.AddDays(-4); day <= today; day = day.AddDays(1))
        {
            Assert.That(await plugIn.TryWriteAsync(day, "entry").ConfigureAwait(false), Is.True);
        }

        Assert.That(this.GetFileNames(), Is.EquivalentTo(new[] { "log20200101.txt", "trades-2026-12-30.txt", "trades-2026-12-31.txt", "trades-2027-01-01.txt" }));
    }

    /// <summary>All files together never exceed the maximum size: the oldest are deleted first, and a full file of the current day isn't extended.</summary>
    [Test]
    public async Task MaximumSizeIsKeptAsync()
    {
        var plugIn = new TradeLogPlugIn { Configuration = new TradeLogConfiguration { DirectoryPath = this._directory, MaximumSizeInMegabytes = 1 } };
        var today = new DateOnly(2027, 1, 1);
        var entry = new string('x', 400 * 1024);
        await plugIn.TryWriteAsync(today.AddDays(-2), entry).ConfigureAwait(false);
        await plugIn.TryWriteAsync(today.AddDays(-1), entry).ConfigureAwait(false);
        Assert.That(this.GetFileNames(), Has.Length.EqualTo(2));

        await plugIn.TryWriteAsync(today, entry).ConfigureAwait(false);
        Assert.That(this.GetFileNames(), Is.EquivalentTo(new[] { "trades-2026-12-31.txt", "trades-2027-01-01.txt" }));

        await plugIn.TryWriteAsync(today, entry).ConfigureAwait(false);
        await plugIn.TryWriteAsync(today, entry).ConfigureAwait(false);
        Assert.That(this.GetFileNames(), Is.EquivalentTo(new[] { "trades-2027-01-01.txt" }));
        Assert.That(await plugIn.TryWriteAsync(today, "too much").ConfigureAwait(false), Is.False);
    }

    /// <summary>A trade succeeds even if the log can't be written.</summary>
    [Test]
    public async Task TradeSucceedsWithoutLogAsync()
    {
        // A file is where the directory should be.
        await File.WriteAllTextAsync(this._directory, string.Empty).ConfigureAwait(false);
        try
        {
            var (knight, elf) = await this.CreatePlayersAsync().ConfigureAwait(false);
            var armor = await AddItemAsync(knight, 20, this._armor).ConfigureAwait(false);
            await OpenTradeAsync(knight, elf).ConfigureAwait(false);
            await new MoveItemAction().MoveItemAsync(knight, 20, Storages.Inventory, 0, Storages.Trade).ConfigureAwait(false);
            await FinishTradeAsync(knight, elf).ConfigureAwait(false);

            Assert.That(elf.Inventory!.Items, Does.Contain(armor));
            Assert.That(knight.PlayerState.CurrentState, Is.EqualTo(PlayerState.EnteredWorld));
            Assert.That(elf.PlayerState.CurrentState, Is.EqualTo(PlayerState.EnteredWorld));
        }
        finally
        {
            File.Delete(this._directory);
        }
    }

    private static async Task<BasicModel.Item> AddItemAsync(Player player, byte slot, ItemDefinition definition, byte level = 0, byte durability = 1)
    {
        var item = new BasicModel.Item { Id = Guid.NewGuid(), Definition = definition, Durability = durability, Level = level };
        Assert.That(await player.Inventory!.AddItemAsync(slot, item).ConfigureAwait(false), Is.True);
        return item;
    }

    private static async Task OpenTradeAsync(Player first, Player second)
    {
        await new TradeRequestAction().RequestTradeAsync(first, second).ConfigureAwait(false);
        await new TradeAcceptAction().HandleTradeAcceptAsync(second, true).ConfigureAwait(false);
        Assert.That(first.TradingPartner, Is.SameAs(second));
    }

    private static async Task FinishTradeAsync(Player first, Player second)
    {
        var button = new TradeButtonAction();
        await button.TradeButtonChangedAsync(second, TradeButtonState.Checked).ConfigureAwait(false);
        await button.TradeButtonChangedAsync(first, TradeButtonState.Checked).ConfigureAwait(false);
        Assert.That(first.TradingPartner, Is.Null);
    }

    private async Task<(Player Knight, Player Elf)> CreatePlayersAsync()
    {
        var knight = await PlayerTestHelper.CreatePlayerAsync(this._game).ConfigureAwait(false);
        knight.SelectedCharacter!.Name = "Knight";
        knight.Account!.LoginName = "knight01";
        var elf = await PlayerTestHelper.CreatePlayerAsync(this._game).ConfigureAwait(false);
        elf.SelectedCharacter!.Name = "Elf";
        elf.Account!.LoginName = "elf01";
        return (knight, elf);
    }

    private string[] GetFileNames() => Directory.GetFiles(this._directory).Select(path => Path.GetFileName(path)).ToArray();

    private string[] ReadLines() => Directory.Exists(this._directory) ? Directory.GetFiles(this._directory).SelectMany(File.ReadAllLines).ToArray() : [];
}
