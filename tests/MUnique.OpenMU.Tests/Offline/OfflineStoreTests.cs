// <copyright file="OfflineStoreTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.Offline;

using System.ComponentModel;
using System.IO;
using Moq;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlayerActions.Duel;
using MUnique.OpenMU.GameLogic.PlayerActions.PlayerStore;
using MUnique.OpenMU.GameLogic.PlayerShopCurrencies;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Properties;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.InMemory;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests for the offline store (<c>/offtrade</c>), see <see cref="OfflineStorePlugIn"/>.
/// </summary>
[TestFixture]
public class OfflineStoreTests
{
    private const string SellerLoginName = "seller01";
    private const string SellerName = "Seller";
    private const int Price = 3_000_000;

    private readonly ItemDefinition _armor = new BasicModel.ItemDefinition { Number = 1, Group = 8, Width = 2, Height = 2, Durability = 50, Name = "Dragon Armor" };
    private string _directory = null!;
    private OfflineStorePlugIn _plugIn = null!;
    private GameContext _game = null!;

    /// <summary>Creates a game context and the plugin with an own directory.</summary>
    [SetUp]
    public void SetUp()
    {
        this._directory = Path.Combine(Path.GetTempPath(), "openmu-offline-store-" + Guid.NewGuid().ToString("N"));
        this._plugIn = this.CreatePlugIn();
        this._game = (GameContext)GameContextTestHelper.CreateGameContext();
    }

    /// <summary>Deletes the files and stops the timers.</summary>
    [TearDown]
    public async Task TearDownAsync()
    {
        await this._game.DisposeAsync().ConfigureAwait(false);
        if (Directory.Exists(this._directory))
        {
            Directory.Delete(this._directory, true);
        }
    }

    /// <summary>The store sells after the player left, and the session ends when everything is sold.</summary>
    [Test]
    public async Task StoreSellsUntilItIsEmptyAsync()
    {
        var seller = await this.CreateSellerAsync(2).ConfigureAwait(false);
        var buyer = await this.CreateBuyerAsync(2 * Price).ConfigureAwait(false);

        await this._plugIn.HandleCommandAsync(seller, "/offtrade").ConfigureAwait(false);

        Assert.That(seller.PlayerState.CurrentState.IsDisconnectedOrFinished(), Is.True);
        var store = this.GetStore();
        Assert.That(store.ShopStorage!.StoreOpen, Is.True);
        Assert.That(store.SelectedCharacter!.StoreName, Is.EqualTo("Cheap armor"));

        await BuyAsync(buyer, store, 0).ConfigureAwait(false);
        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);
        Assert.That(this._game.OfflinePlayerManager.IsActive(SellerLoginName), Is.True, "one item is left");
        Assert.That(store.Money, Is.EqualTo(Price));

        await BuyAsync(buyer, store, 1).ConfigureAwait(false);
        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);
        Assert.That(this._game.OfflinePlayerManager.IsActive(SellerLoginName), Is.False);
        Assert.That(store.IsDisposed, Is.True);
        Assert.That(buyer.Inventory!.Items.Count(), Is.EqualTo(2));
        Assert.That(buyer.Money, Is.Zero);

        var character = (await this.LoadAccountAsync(this._game).ConfigureAwait(false)).Characters.Single();
        Assert.That(character.Inventory!.Money, Is.EqualTo(2 * Price));
        Assert.That(character.Inventory.Items, Is.Empty);
        Assert.That(character.IsStoreOpened, Is.False);
    }

    /// <summary>The command does nothing without an open store with items, outside of the safe zone or during an event.</summary>
    /// <param name="isStoreOpen">If set to <c>true</c>, the store is open.</param>
    /// <param name="itemCount">The number of items in the store.</param>
    /// <param name="isSafezone">If set to <c>true</c>, the player is in a safe zone.</param>
    /// <param name="message">The expected message.</param>
    [TestCase(false, 1, true, nameof(PlayerMessage.OfflineStoreNotOpen))]
    [TestCase(true, 0, true, nameof(PlayerMessage.OfflineStoreNotOpen))]
    [TestCase(true, 1, false, nameof(PlayerMessage.OfflineStoreOnlyInSafezone))]
    public async Task CommandIsRefusedAsync(bool isStoreOpen, int itemCount, bool isSafezone, string message)
    {
        var seller = await this.CreateSellerAsync(itemCount, isSafezone).ConfigureAwait(false);
        seller.ShopStorage!.StoreOpen = isStoreOpen;

        await this._plugIn.HandleCommandAsync(seller, "/offtrade").ConfigureAwait(false);

        VerifyMessage(seller, seller.GetLocalizedMessage(message));
        Assert.That(seller.PlayerState.CurrentState, Is.EqualTo(PlayerState.EnteredWorld));
        Assert.That(this._game.OfflinePlayerManager.IsActive(SellerLoginName), Is.False);
    }

    /// <summary>The character leaves its party, so that the store takes no share of the experience.</summary>
    [Test]
    public async Task StoreIsInNoPartyAsync()
    {
        var seller = await this.CreateSellerAsync().ConfigureAwait(false);
        var friend = await this.CreateBuyerAsync(0).ConfigureAwait(false);
        var party = this._game.PartyManager.CreateParty();
        await party.AddAsync(friend).ConfigureAwait(false);
        await party.AddAsync(seller).ConfigureAwait(false);

        await this._plugIn.HandleCommandAsync(seller, "/offtrade").ConfigureAwait(false);
        Assert.That(this.GetStore().Party, Is.Null);
        Assert.That(friend.Party, Is.Null, "a party of one member is over");

        var eventArgs = new CancelEventArgs();
        await this._plugIn.PartyRequestingAsync(friend, this.GetStore(), eventArgs).ConfigureAwait(false);
        Assert.That(eventArgs.Cancel, Is.True);
        VerifyMessage(friend, "Seller is offline, only the store is open.");
    }

    /// <summary>Whoever wants to talk to, trade or duel with the owner learns that it's away, and a duel request is refused.</summary>
    [Test]
    public async Task RequestsAreAnsweredAsync()
    {
        await this._plugIn.HandleCommandAsync(await this.CreateSellerAsync().ConfigureAwait(false), "/offtrade").ConfigureAwait(false);
        var duelConfiguration = new Mock<DuelConfiguration>();
        duelConfiguration.Setup(c => c.DuelAreas).Returns([new DuelArea { Index = 0 }]);
        this._game.DuelRoomManager = new DuelRoomManager(duelConfiguration.Object);
        this._game.PlugInManager.RegisterPlugInAtPlugInPoint<IDuelRequestedPlugIn>(this._plugIn);
        var buyer = await this.CreateBuyerAsync(0).ConfigureAwait(false);
        var store = this.GetStore();

        await this._plugIn.TradeRequestedAsync(buyer, store).ConfigureAwait(false);
        VerifyMessage(buyer, "Seller is offline, only the store is open.", 1);
        this._plugIn.WhisperMessageReceived(buyer, store, "Hello", new CancelEventArgs());
        VerifyMessage(buyer, "Seller is offline, only the store is open.", 2);
        await new DuelActions().HandleDuelRequestAsync(buyer, store).ConfigureAwait(false);
        VerifyMessage(buyer, "Seller is offline, only the store is open.", 3);
        Assert.That(buyer.DuelRoom, Is.Null);
        Assert.That(store.DuelRoom, Is.Null);
    }

    /// <summary>The session ends when the maximum duration is over, and the items stay in the store.</summary>
    [Test]
    public async Task StoreEndsAfterMaximumDurationAsync()
    {
        await this._plugIn.HandleCommandAsync(await this.CreateSellerAsync().ConfigureAwait(false), "/offtrade").ConfigureAwait(false);
        this.GetStore().StartTimestamp = DateTime.UtcNow.AddDays(-3).AddMinutes(1);
        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);
        Assert.That(this._game.OfflinePlayerManager.IsActive(SellerLoginName), Is.True);

        this.GetStore().StartTimestamp = DateTime.UtcNow.AddDays(-3);
        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);

        Assert.That(this._game.OfflinePlayerManager.IsActive(SellerLoginName), Is.False);
        Assert.That((await this.LoadAccountAsync(this._game).ConfigureAwait(false)).Characters.Single().Inventory!.Items, Has.Count.EqualTo(1));
    }

    /// <summary>A store whose character got disconnected, e.g. by a game master, doesn't stay in the list of the sessions.</summary>
    [Test]
    public async Task DisconnectedStoreEndsAsync()
    {
        await this._plugIn.HandleCommandAsync(await this.CreateSellerAsync().ConfigureAwait(false), "/offtrade").ConfigureAwait(false);
        await this.GetStore().DisconnectAsync().ConfigureAwait(false);

        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);

        Assert.That(this._game.OfflinePlayerManager.IsActive(SellerLoginName), Is.False);
    }

    /// <summary>An open store is opened again after a restart, with the time when its owner left. A store which ended isn't.</summary>
    [Test]
    public async Task StoreOpensAgainAfterRestartAsync()
    {
        await this._plugIn.HandleCommandAsync(await this.CreateSellerAsync().ConfigureAwait(false), "/offtrade").ConfigureAwait(false);
        var startedAt = DateTime.UtcNow.AddDays(-1);
        this.GetStore().StartTimestamp = startedAt;
        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);

        // The shutdown stops the periodic tasks and disconnects the players. A run which is late must not remove the store from the file.
        this._game.StopPeriodicTasks();
        await this.GetStore().DisconnectAsync().ConfigureAwait(false);
        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);

        var loginServer = new LoginServer.LoginServer();
        await using (var restarted = await this.CreateGameServerAsync(loginServer).ConfigureAwait(false))
        {
            var plugIn = this.CreatePlugIn();
            await plugIn.ExecuteTaskAsync(restarted).ConfigureAwait(false);

            Assert.That(restarted.OfflinePlayerManager.TryGetPlayer(SellerLoginName, out var player), Is.True);
            Assert.That(player, Is.InstanceOf<OfflineStorePlayer>());
            Assert.That(player!.ShopStorage!.StoreOpen, Is.True);
            Assert.That(player.StartTimestamp, Is.EqualTo(startedAt));
            Assert.That(await loginServer.TryLoginAsync(SellerLoginName, 1).ConfigureAwait(false), Is.False, "the store holds the account");

            await restarted.OfflinePlayerManager.StopAsync(SellerLoginName).ConfigureAwait(false);
            Assert.That(await loginServer.TryLoginAsync(SellerLoginName, 1).ConfigureAwait(false), Is.True, "the account is free again");
            await plugIn.ExecuteTaskAsync(restarted).ConfigureAwait(false);
        }

        await using var restartedAgain = await this.CreateGameServerAsync(new LoginServer.LoginServer()).ConfigureAwait(false);
        await this.CreatePlugIn().ExecuteTaskAsync(restartedAgain).ConfigureAwait(false);
        Assert.That(restartedAgain.OfflinePlayerManager.IsActive(SellerLoginName), Is.False);
    }

    /// <summary>The file of the previous version of the server, which doesn't know the hunting ground, opens the stores as well.</summary>
    [Test]
    public async Task FileOfPreviousVersionIsReadAsync()
    {
        Directory.CreateDirectory(this._directory);
        var content = $$"""[{"LoginName":"{{SellerLoginName}}","CharacterName":"{{SellerName}}","ClientIpAddress":"10.0.0.1","StartedAtUtc":"{{DateTime.UtcNow.AddDays(-1):O}}"}]""";
        await File.WriteAllTextAsync(Path.Combine(this._directory, "offline-stores-0.json"), content).ConfigureAwait(false);

        await using var restarted = await this.CreateGameServerAsync(new LoginServer.LoginServer()).ConfigureAwait(false);
        await this.CreatePlugIn().ExecuteTaskAsync(restarted).ConfigureAwait(false);

        Assert.That(restarted.OfflinePlayerManager.TryGetPlayer(SellerLoginName, out var player), Is.True);
        Assert.That(player, Is.InstanceOf<OfflineStorePlayer>());
        Assert.That(player!.ClientIpAddress, Is.EqualTo("10.0.0.1"));
    }

    /// <summary>After a restart, a store isn't opened again when its owner plays already or got banned.</summary>
    /// <param name="isOwnerLoggedIn">If set to <c>true</c>, the owner plays already.</param>
    /// <param name="state">The state of the account.</param>
    [TestCase(true, AccountState.Normal)]
    [TestCase(false, AccountState.Banned)]
    [TestCase(false, AccountState.TemporarilyBanned)]
    public async Task StoreStaysClosedAfterRestartAsync(bool isOwnerLoggedIn, AccountState state)
    {
        await this._plugIn.HandleCommandAsync(await this.CreateSellerAsync().ConfigureAwait(false), "/offtrade").ConfigureAwait(false);
        await this._plugIn.ExecuteTaskAsync(this._game).ConfigureAwait(false);

        var loginServer = new LoginServer.LoginServer();
        await using var restarted = await this.CreateGameServerAsync(loginServer, state).ConfigureAwait(false);
        if (isOwnerLoggedIn)
        {
            Assert.That(await loginServer.TryLoginAsync(SellerLoginName, 0).ConfigureAwait(false), Is.True);
        }

        await this.CreatePlugIn().ExecuteTaskAsync(restarted).ConfigureAwait(false);

        Assert.That(restarted.OfflinePlayerManager.IsActive(SellerLoginName), Is.False);
        Assert.That(await restarted.GetPlayersAsync().ConfigureAwait(false), Is.Empty);
        Assert.That(await loginServer.TryLoginAsync(SellerLoginName, 1).ConfigureAwait(false), Is.EqualTo(!isOwnerLoggedIn));
    }

    private static async Task BuyAsync(Player buyer, Player store, int itemIndex)
        => await new BuyRequestAction().BuyItemAsync(buyer, store, (byte)(InventoryConstants.FirstStoreItemSlotIndex + (itemIndex * 2))).ConfigureAwait(false);

    private static void VerifyMessage(Player player, string message, int times = 1)
        => Mock.Get(player.ViewPlugIns.GetPlugIn<IShowMessagePlugIn>()!).Verify(p => p.ShowMessageAsync(message, MessageType.BlueNormal), Times.Exactly(times));

    private OfflineStorePlugIn CreatePlugIn() => new() { Configuration = new OfflineStoreConfiguration { DirectoryPath = this._directory } };

    private OfflineStorePlayer GetStore() => this._game.OfflinePlayerManager.OfflinePlayers.OfType<OfflineStorePlayer>().Single();

    private async Task<Account> LoadAccountAsync(IGameContext gameContext)
    {
        using var context = gameContext.PersistenceContextProvider.CreateNewPlayerContext(gameContext.Configuration);
        return (await context.GetAccountByLoginNameAsync(SellerLoginName).ConfigureAwait(false))!;
    }

    private async Task<Player> CreateBuyerAsync(int money)
    {
        var buyer = await PlayerTestHelper.CreatePlayerAsync(this._game).ConfigureAwait(false);
        buyer.SelectedCharacter!.Name = "Buyer";
        buyer.TryAddMoney(money);
        return buyer;
    }

    private async Task<GameServerContext> CreateGameServerAsync(ILoginServer loginServer, AccountState state = AccountState.Normal)
    {
        var context = LoginTestSetup.CreateGameServerContext(new InMemoryPersistenceContextProvider(), loginServer);
        await this.SaveSellerAsync(context, 1, state).ConfigureAwait(false);
        return context;
    }

    private async Task<Player> CreateSellerAsync(int itemCount = 1, bool isSafezone = true)
    {
        var character = await this.SaveSellerAsync(this._game, itemCount, AccountState.Normal).ConfigureAwait(false);
        var seller = await PlayerTestHelper.CreatePlayerAsync(this._game, character).ConfigureAwait(false);
        seller.Account!.LoginName = SellerLoginName;
        seller.CurrentMap!.Terrain.SafezoneMap[seller.Position.X, seller.Position.Y] = isSafezone;
        Assert.That(seller.ShopStorage!.StoreOpen, Is.True);
        return seller;
    }

    /// <summary>
    /// Saves the account of the seller, with a character whose store is open.
    /// </summary>
    private async Task<Character> SaveSellerAsync(IGameContext gameContext, int itemCount, AccountState state)
    {
        using var context = gameContext.PersistenceContextProvider.CreateNewPlayerContext(gameContext.Configuration);
        var account = context.CreateNew<Account>();
        account.LoginName = SellerLoginName;
        account.State = state;
        var character = context.CreateNew<Character>();
        character.Name = SellerName;
        character.CharacterClass = context.CreateNew<CharacterClass>();
        character.CharacterClass.HomeMap = gameContext.Configuration.Maps.First();
        character.CurrentMap = character.CharacterClass.HomeMap;
        character.StoreName = "Cheap armor";
        character.IsStoreOpened = true;
        character.Inventory = context.CreateNew<ItemStorage>();
        for (var i = 0; i < itemCount; i++)
        {
            var item = context.CreateNew<Item>();
            item.Definition = this._armor;
            item.Durability = 50;
            item.ItemSlot = (byte)(InventoryConstants.FirstStoreItemSlotIndex + (i * 2));
            item.SetStorePrice(new ShopPrice(Price));
            character.Inventory.Items.Add(item);
        }

        account.Characters.Add(character);
        await context.SaveChangesAsync().ConfigureAwait(false);
        return character;
    }
}
