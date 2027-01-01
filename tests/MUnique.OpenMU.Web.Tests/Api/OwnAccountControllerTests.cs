// <copyright file="OwnAccountControllerTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.Text.Json.Nodes;
using System.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.AccountLinking;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Legend;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Web.AdminPanel.API;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.AdminPanel.Operations.AccountMail;
using MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests for the <see cref="OwnAccountController"/>, with which players see their own account on the website.
/// </summary>
[TestFixture]
public class OwnAccountControllerTests
{
    private const string Password = "secret1";

    private InMemoryPersistenceContextProvider _persistence = null!;
    private GameConfiguration _configuration = null!;
    private OwnAccountController _controller = null!;
    private InMemoryAdminAuditRepository _audit = null!;
    private Dictionary<string, byte> _online = null!;
    private Mock<IGameServer> _gameServer = null!;
    private Mock<IGameServer> _otherGameServer = null!;
    private PlayerTelegramBot _telegramBot = null!;
    private string _role = null!;
    private int? _reservation;
    private int _refusedReservations;

    /// <summary>
    /// Sets up an account with a VIP status and three characters.
    /// </summary>
    /// <returns>The task.</returns>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._persistence = new InMemoryPersistenceContextProvider();
        using (var context = this._persistence.CreateNewContext())
        {
            this._configuration = context.CreateNew<GameConfiguration>();
            foreach (var definition in new[] { Stats.IsVip, LegendPlugIn.Status, PveBuffPlugIn.Status, Stats.Level, Stats.Resets })
            {
                var attribute = context.CreateNew<AttributeDefinition>();
                attribute.Id = definition.Id;
                attribute.Designation = definition.Designation;
                this._configuration.Attributes.Add(attribute);
            }
        }

        using (var context = this._persistence.CreateNewPlayerContext(this._configuration))
        {
            var account = context.CreateNew<Account>();
            account.LoginName = "player";
            account.PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password, 4);
            foreach (var (name, level, resets) in new[] { ("Mage", 380, 2), ("Hunter", 10, 5), ("Elf", 399, 2) })
            {
                var character = context.CreateNew<Character>();
                character.Name = name;
                character.Attributes.Add(context.CreateNew<StatAttribute>(this.GetAttribute(Stats.Level), (float)level));
                character.Attributes.Add(context.CreateNew<StatAttribute>(this.GetAttribute(Stats.Resets), (float)resets));
                account.Characters.Add(character);
            }

            this.AddGrant(context, account, Stats.IsVip, DateTime.UtcNow.AddDays(3));
            this.AddGrant(context, account, LegendPlugIn.Status, DateTime.UtcNow.AddDays(-1));
            this.AddGrant(context, account, PveBuffPlugIn.Status, DateTime.UtcNow.AddDays(1));
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        this._online = [];
        this._role = AdminRoles.Registration;
        this._audit = new InMemoryAdminAuditRepository();
        var login = new Mock<ILoginServer>();
        login.Setup(l => l.GetSnapshotAsync()).Returns(() => ValueTask.FromResult(this._online));
        (this._reservation, this._refusedReservations) = (null, 0);
        login.Setup(l => l.TryReserveAccountAsync("player", It.IsAny<int>())).Returns((string _, int id) =>
        {
            this._reservation = this._refusedReservations-- > 0 ? null : id;
            return ValueTask.FromResult(this._reservation == id);
        });
        login.Setup(l => l.ReleaseAccountReservationAsync("player", It.IsAny<int>())).Returns((string _, int id) =>
        {
            this._reservation = this._reservation == id ? null : this._reservation;
            return ValueTask.CompletedTask;
        });
        (this._gameServer, this._otherGameServer) = (CreateGameServer(1), CreateGameServer(2));
        var servers = new Mock<IServerProvider>();
        servers.Setup(s => s.Servers).Returns([this._otherGameServer.Object, this._gameServer.Object]);
        var configurations = new Mock<IDataSource<GameConfiguration>>();
        configurations.Setup(c => c.GetOwnerAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(this._configuration);
        this._telegramBot?.Dispose();
        this._telegramBot = new PlayerTelegramBot(this._persistence, servers.Object, new PlayerTelegramSettings(), NullLogger<PlayerTelegramBot>.Instance);
        var executor = AdminOperationTestServices.CreateExecutor("api", this._audit, () => new AdminActor("website-id", "website", "api", [this._role]));
        this._controller = new OwnAccountController(new OwnAccountOperations(this._persistence, configurations.Object, servers.Object, login.Object, new AccountMailSettings(), this._telegramBot, executor));
    }

    /// <summary>The right password shows the statuses and the characters, the strongest one first, but no secret.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OwnerSeesAccountAsync()
    {
        this._online["player"] = 1;

        var account = await this.GetAsync(await this.SignInAsync().ConfigureAwait(false)).ConfigureAwait(false);

        Assert.That((string?)account["loginName"], Is.EqualTo("player"));
        Assert.That((string?)account["state"], Is.EqualTo("Normal"));
        Assert.That((bool?)account["online"], Is.True);
        Assert.That((bool?)account["vip"]!["permanent"], Is.False);
        Assert.That((DateTime?)account["vip"]!["untilUtc"], Is.InRange(DateTime.UtcNow.AddDays(2.9), DateTime.UtcNow.AddDays(3)));
        Assert.That(account["legend"], Is.Null);
        Assert.That((DateTime?)account["pveBuff"]!["untilUtc"], Is.InRange(DateTime.UtcNow.AddDays(0.9), DateTime.UtcNow.AddDays(1)));
        Assert.That((bool?)account["isVaultExtended"], Is.False);
        Assert.That((bool?)account["hasFarmReturn"], Is.False);
        Assert.That(account["discord"], Is.Null);
        Assert.That(account["characters"]!.AsArray().Select(c => (string?)c!["name"]), Is.EqualTo(new[] { "Hunter", "Elf", "Mage" }));
        Assert.That((int?)account["characters"]![0]!["resets"], Is.EqualTo(5));
        Assert.That((int?)account["characters"]![0]!["level"], Is.EqualTo(10));
        Assert.That(account.ToJsonString(), Does.Not.Contain("$2"));
    }

    /// <summary>A status without an end is shown as a permanent one.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task PermanentStatusAsync()
    {
        using (var context = this._persistence.CreateNewPlayerContext(this._configuration))
        {
            this.AddGrant(context, (await context.GetAccountByLoginNameAsync("player").ConfigureAwait(false))!, LegendPlugIn.Status, null);
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        var account = await this.GetAsync(await this.SignInAsync().ConfigureAwait(false)).ConfigureAwait(false);

        Assert.That((bool?)account["legend"]!["permanent"], Is.True);
        Assert.That(account["legend"]!["untilUtc"], Is.Null);
    }

    /// <summary>An unknown login and a wrong password give the same error.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="password">The password.</param>
    [TestCase("player", "wrong12")]
    [TestCase("player", "")]
    [TestCase("nobody", Password)]
    public void WrongCredentialsAreRejected(string loginName, string password)
    {
        var credentials = new OwnAccountPassword { Password = password };
        var signIn = Assert.ThrowsAsync<AdminOperationException>(async () => await this._controller.SignInAsync(loginName, credentials, CancellationToken.None).ConfigureAwait(false));
        var code = Assert.ThrowsAsync<AdminOperationException>(async () => await this._controller.CreateDiscordCodeAsync(loginName, credentials, CancellationToken.None).ConfigureAwait(false));

        Assert.That(signIn!.Kind, Is.EqualTo(AdminOperationErrorKind.InvalidInput));
        Assert.That(signIn.Message, Is.EqualTo("The login or the password is wrong."));
        Assert.That(code!.Message, Is.EqualTo(signIn.Message));
    }

    /// <summary>Without the right stamp the API key of the website can't read an account.</summary>
    /// <param name="stamp">The stamp.</param>
    [TestCase("")]
    [TestCase("0000000000000000000000000000000000000000000000000000000000000000")]
    public void WrongStampIsRejected(string stamp)
    {
        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this.GetAsync(stamp).ConfigureAwait(false));

        Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.InvalidInput));
    }

    /// <summary>A new password and a promotion to game master end the session.</summary>
    /// <param name="becomesGameMaster">If set to <c>true</c>, the account becomes a game master; otherwise, its password changes.</param>
    /// <returns>The task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task ChangeEndsSessionAsync(bool becomesGameMaster)
    {
        var stamp = await this.SignInAsync().ConfigureAwait(false);
        using (var context = this._persistence.CreateNewPlayerContext(this._configuration))
        {
            var account = (await context.GetAccountByLoginNameAsync("player").ConfigureAwait(false))!;
            if (becomesGameMaster)
            {
                account.State = AccountState.GameMaster;
            }
            else
            {
                Assert.That(await context.TryReplacePasswordHashAsync(account.GetId(), BCrypt.Net.BCrypt.HashPassword("better2", 4)).ConfigureAwait(false), Is.True);
            }

            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        Assert.ThrowsAsync<AdminOperationException>(async () => await this.GetAsync(stamp).ConfigureAwait(false));
        if (becomesGameMaster)
        {
            var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this.SignInAsync().ConfigureAwait(false));
            Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.Forbidden));
            Assert.That(error.Message, Does.Contain("administrator"));
        }
    }

    /// <summary>The code links a Discord user, which the account shows then, and neither the code nor the password is audited.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task DiscordCodeLinksUserAsync()
    {
        var result = await this._controller.CreateDiscordCodeAsync("player", new OwnAccountPassword { Password = Password }, CancellationToken.None).ConfigureAwait(false);
        var code = (string)result["code"]!;
        var links = new AccountLinkService(() => this._persistence.CreateNewPlayerContext(this._configuration));

        Assert.That((await links.LinkAsync(AccountLinkService.DiscordProvider, code, "42", "discorduser").ConfigureAwait(false))?.CharacterName, Is.EqualTo("Hunter"));

        var account = await this.GetAsync(await this.SignInAsync().ConfigureAwait(false)).ConfigureAwait(false);
        Assert.That((string?)account["discord"]!["userName"], Is.EqualTo("discorduser"));
        var (audited, _) = await this._audit.ReadAsync(0, 100).ConfigureAwait(false);
        var entries = string.Join('\n', audited.Select(e => $"{e.Operation} {e.ArgumentsJson} {e.ResultJson}"));
        Assert.That(entries, Does.Contain("accounts_create_discord_code"));
        Assert.That(entries, Does.Not.Contain(code));
        Assert.That(entries, Does.Not.Contain(Password));
    }

    /// <summary>The link of the website leads to the bot, links the account, and its code isn't audited; the owner turns the messages off again.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task TelegramLinkAndMessagesAsync()
    {
        var stamp = await this.SignInAsync().ConfigureAwait(false);
        var request = new OwnAccountTelegramLink { Stamp = stamp, Language = "ka" };
        var unavailable = Assert.ThrowsAsync<AdminOperationException>(async () => await this._controller.CreateTelegramLinkAsync("player", request, CancellationToken.None).ConfigureAwait(false));
        Assert.That(unavailable!.Kind, Is.EqualTo(AdminOperationErrorKind.Unavailable));
        Assert.That((bool)(await this.GetAsync(stamp).ConfigureAwait(false))["telegram"]!["available"]!, Is.False);

        typeof(PlayerTelegramBot).GetProperty(nameof(PlayerTelegramBot.UserName))!.SetValue(this._telegramBot, "old_mu_bot");
        var wrongStamp = new OwnAccountTelegramLink { Stamp = "wrong" };
        Assert.ThrowsAsync<AdminOperationException>(async () => await this._controller.CreateTelegramLinkAsync("player", wrongStamp, CancellationToken.None).ConfigureAwait(false));
        var result = await this._controller.CreateTelegramLinkAsync("player", request, CancellationToken.None).ConfigureAwait(false);
        var message = (string)result["message"]!;
        Assert.That((string?)result["url"], Is.EqualTo("https://t.me/old_mu_bot?start=" + message.Split(' ')[1]));
        Assert.That(message, Does.EndWith("_ka"));

        var links = new AccountLinkService(() => this._persistence.CreateNewPlayerContext(this._configuration));
        Assert.That((await new PlayerTelegramCommands(links, new PlayerTelegramSettings()).ExecuteAsync("42", null, message).ConfigureAwait(false)).Text, Does.Contain("Hunter"));
        var telegram = (await this.GetAsync(stamp).ConfigureAwait(false))["telegram"]!;
        Assert.That(((bool)telegram["available"]!, (bool)telegram["notifications"]!["death"]!, (bool)telegram["notifications"]!["restart"]!, (bool)telegram["notifications"]!["level"]!), Is.EqualTo((true, true, true, true)));

        var turnedOff = await this._controller.SetNotificationAsync("player", new OwnAccountNotification { Stamp = stamp, Service = "telegram", Type = "death" }, CancellationToken.None).ConfigureAwait(false);
        Assert.That(((bool)turnedOff["notifications"]!["death"]!, (bool)turnedOff["notifications"]!["restart"]!), Is.EqualTo((false, true)));
        turnedOff = await this._controller.SetNotificationAsync("player", new OwnAccountNotification { Stamp = stamp, Service = "telegram", Type = "level" }, CancellationToken.None).ConfigureAwait(false);
        Assert.That(((bool)turnedOff["notifications"]!["restart"]!, (bool)turnedOff["notifications"]!["level"]!), Is.EqualTo((true, false)));

        Assert.That((bool)(await this._controller.UnlinkTelegramAsync("player", new OwnAccountSession { Stamp = stamp }, CancellationToken.None).ConfigureAwait(false))["unlinked"]!, Is.True);
        Assert.That((await this.GetAsync(stamp).ConfigureAwait(false))["telegram"]!["notifications"], Is.Null);
        var (audited, _) = await this._audit.ReadAsync(0, 100).ConfigureAwait(false);
        var entries = string.Join('\n', audited.Select(e => $"{e.Operation} {e.ArgumentsJson} {e.ResultJson}"));
        Assert.That(entries, Does.Contain("accounts_create_telegram_link").And.Contain("accounts_set_notification").And.Contain("accounts_unlink_telegram"));
        Assert.That(entries, Does.Not.Contain(message.Split(' ')[1].Split('_')[0]).And.Not.Contain(stamp));
    }

    /// <summary>Only the messages about the own characters can be turned on, and only for a linked user.</summary>
    /// <param name="service">The service.</param>
    /// <param name="type">The type of the messages.</param>
    /// <param name="expected">The expected error; <c>null</c>, if it works.</param>
    /// <returns>The task.</returns>
    [TestCase("discord", "death", null)]
    [TestCase("discord", "restart", null)]
    [TestCase("discord", "friend", AdminOperationErrorKind.InvalidInput)]
    [TestCase("email", "death", AdminOperationErrorKind.InvalidInput)]
    [TestCase("discord", "level", AdminOperationErrorKind.InvalidInput)]
    [TestCase("telegram", "death", AdminOperationErrorKind.Conflict)]
    [TestCase("telegram", "level", AdminOperationErrorKind.Conflict)]
    public async Task NotificationsNeedLinkAsync(string service, string type, AdminOperationErrorKind? expected)
    {
        var code = (string)(await this._controller.CreateDiscordCodeAsync("player", new OwnAccountPassword { Password = Password }, CancellationToken.None).ConfigureAwait(false))["code"]!;
        await new AccountLinkService(() => this._persistence.CreateNewPlayerContext(this._configuration)).LinkAsync(AccountLinkService.DiscordProvider, code, "42", "discorduser").ConfigureAwait(false);
        var stamp = await this.SignInAsync().ConfigureAwait(false);
        var notification = new OwnAccountNotification { Stamp = stamp, Service = service, Type = type, Enabled = true };

        if (expected is { } kind)
        {
            var exception = Assert.ThrowsAsync<AdminOperationException>(async () => await this._controller.SetNotificationAsync("player", notification, CancellationToken.None).ConfigureAwait(false));
            Assert.That(exception!.Kind, Is.EqualTo(kind));
            return;
        }

        await this._controller.SetNotificationAsync("player", notification, CancellationToken.None).ConfigureAwait(false);
        var notifications = (await this.GetAsync(stamp).ConfigureAwait(false))["discord"]!["notifications"]!;
        Assert.That(((bool)notifications["death"]!, (bool)notifications["restart"]!), Is.EqualTo((type == "death", type == "restart")));
    }

    /// <summary>The owner logs the account out on the game server where it plays, and the stamp isn't audited.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OwnerLogsOutOfGameAsync()
    {
        this._online["player"] = 1;
        var stamp = await this.SignInAsync().ConfigureAwait(false);

        var result = await this.LogOutOfGameAsync(stamp).ConfigureAwait(false);

        Assert.That((bool?)result["loggedOut"], Is.True);
        this._gameServer.Verify(s => s.LogOutAccountAsync("player"), Times.Once);
        this._otherGameServer.Verify(s => s.LogOutAccountAsync(It.IsAny<string>()), Times.Never);
        var (audited, _) = await this._audit.ReadAsync(0, 100).ConfigureAwait(false);
        var entries = string.Join('\n', audited.Select(e => $"{e.Operation} {e.ArgumentsJson} {e.ResultJson}"));
        Assert.That(entries, Does.Contain("accounts_log_out_of_game"));
        Assert.That(entries, Does.Not.Contain(stamp));
    }

    /// <summary>An account which isn't in the game anymore gives no error.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task LogOutOfGameWhenOfflineAsync()
    {
        var result = await this.LogOutOfGameAsync(await this.SignInAsync().ConfigureAwait(false)).ConfigureAwait(false);

        Assert.That((bool?)result["loggedOut"], Is.False);
        this._gameServer.Verify(s => s.LogOutAccountAsync(It.IsAny<string>()), Times.Never);
    }

    /// <summary>Nobody can throw a player out without the right stamp, or with the one of a game master.</summary>
    /// <param name="isGameMaster">If set to <c>true</c>, the stamp is right, but the account became a game master.</param>
    /// <returns>The task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task LogOutOfGameNeedsOwnStampAsync(bool isGameMaster)
    {
        this._online["player"] = 1;
        var stamp = isGameMaster ? await this.SignInAsync().ConfigureAwait(false) : new string('0', 64);
        if (isGameMaster)
        {
            using var context = this._persistence.CreateNewPlayerContext(this._configuration);
            (await context.GetAccountByLoginNameAsync("player").ConfigureAwait(false))!.State = AccountState.GameMaster;
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this.LogOutOfGameAsync(stamp).ConfigureAwait(false));

        Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.InvalidInput));
        this._gameServer.Verify(s => s.LogOutAccountAsync(It.IsAny<string>()), Times.Never);
    }

    /// <summary>A character which isn't in the game is moved in the database, while the login is reserved.</summary>
    /// <param name="hasOfflineSession">If set to <c>true</c>, the account has an offline session, which the game server ends.</param>
    /// <returns>The task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task OwnerMovesSavedCharacterToTownAsync(bool hasOfflineSession)
    {
        this.AddLorencia();
        if (hasOfflineSession)
        {
            // Its login ends a moment after the session.
            this._online["player"] = 1;
            this._refusedReservations = 2;
        }

        var stamp = await this.SignInAsync().ConfigureAwait(false);

        var result = await this.MoveToTownAsync(stamp, "Hunter").ConfigureAwait(false);

        Assert.That((string?)result["status"], Is.EqualTo("moved_offline"));
        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        var account = (await context.GetAccountByLoginNameAsync("player").ConfigureAwait(false))!;
        var character = account.Characters.Single(c => c.Name == "Hunter");
        Assert.That((character.CurrentMap?.Number, character.PositionX, character.PositionY), Is.EqualTo(((short?)0, (byte)130, (byte)120)));
        Assert.That(account.Characters.Where(c => c.Name != "Hunter").Select(c => c.CurrentMap), Is.All.Null);
        Assert.That(this._reservation, Is.Null, "The login is free again.");
        this._gameServer.Verify(s => s.MoveCharacterToTownAsync("player", "Hunter"), hasOfflineSession ? Times.Once : Times.Never);
        var (audited, _) = await this._audit.ReadAsync(0, 100).ConfigureAwait(false);
        var entries = string.Join('\n', audited.Select(e => $"{e.Operation} {e.ArgumentsJson} {e.ResultJson}"));
        Assert.That(entries, Does.Contain("accounts_move_character_to_town").And.Contain("Hunter"));
        Assert.That(entries, Does.Not.Contain(stamp));
    }

    /// <summary>The answer of the game server is passed on, and the saved character isn't touched.</summary>
    /// <param name="answer">The answer of the game server.</param>
    /// <param name="expectedStatus">The expected status.</param>
    /// <returns>The task.</returns>
    [TestCase(TownMoveResult.Moved, "moved")]
    [TestCase(TownMoveResult.Busy, "busy")]
    [TestCase(TownMoveResult.OtherCharacter, "other_character")]
    public async Task OwnerMovesCharacterInGameAsync(TownMoveResult answer, string expectedStatus)
    {
        this.AddLorencia();
        this._online["player"] = 1;
        this._gameServer.Setup(s => s.MoveCharacterToTownAsync("player", "Hunter")).ReturnsAsync(answer);

        var result = await this.MoveToTownAsync(await this.SignInAsync().ConfigureAwait(false), "Hunter").ConfigureAwait(false);

        Assert.That((string?)result["status"], Is.EqualTo(expectedStatus));
        this._otherGameServer.Verify(s => s.MoveCharacterToTownAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        Assert.That((await context.GetAccountByLoginNameAsync("player").ConfigureAwait(false))!.Characters.Select(c => c.CurrentMap), Is.All.Null);
    }

    /// <summary>Nobody moves the character of somebody else, and nobody without the right stamp.</summary>
    /// <param name="isStampRight">If set to <c>true</c>, the stamp is right, but the character isn't one of the account.</param>
    /// <param name="expected">The expected kind of the error.</param>
    /// <returns>The task.</returns>
    [TestCase(true, AdminOperationErrorKind.Conflict)]
    [TestCase(false, AdminOperationErrorKind.InvalidInput)]
    public async Task MoveToTownNeedsOwnCharacterAsync(bool isStampRight, AdminOperationErrorKind expected)
    {
        this.AddLorencia();
        this._online["player"] = 1;
        using (var context = this._persistence.CreateNewPlayerContext(this._configuration))
        {
            var stranger = context.CreateNew<Account>();
            stranger.LoginName = "stranger";
            var character = context.CreateNew<Character>();
            character.Name = "Stranger";
            stranger.Characters.Add(character);
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        var stamp = isStampRight ? await this.SignInAsync().ConfigureAwait(false) : new string('0', 64);

        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this.MoveToTownAsync(stamp, isStampRight ? "Stranger" : "Hunter").ConfigureAwait(false));

        Assert.That(error!.Kind, Is.EqualTo(expected));
        this._gameServer.Verify(s => s.MoveCharacterToTownAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    /// <summary>When the account logs in at the same moment, nothing is changed.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task MoveToTownDuringLoginAsync()
    {
        this.AddLorencia();
        this._refusedReservations = int.MaxValue;
        var stamp = await this.SignInAsync().ConfigureAwait(false);

        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this.MoveToTownAsync(stamp, "Hunter").ConfigureAwait(false));

        Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.Conflict));
        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        Assert.That((await context.GetAccountByLoginNameAsync("player").ConfigureAwait(false))!.Characters.Select(c => c.CurrentMap), Is.All.Null);
    }

    /// <summary>An API key without the registration role is refused.</summary>
    [Test]
    public void OtherRoleIsRefused()
    {
        this._role = AdminRoles.CashShop;

        var error = Assert.ThrowsAsync<AdminOperationException>(async () => await this.SignInAsync().ConfigureAwait(false));

        Assert.That(error!.Kind, Is.EqualTo(AdminOperationErrorKind.Forbidden));
    }

    private static Mock<IGameServer> CreateGameServer(int id)
    {
        var server = new Mock<IGameServer>();
        server.Setup(s => s.Id).Returns(id);
        server.Setup(s => s.LogOutAccountAsync("player")).ReturnsAsync(true);
        return server;
    }

    private AttributeDefinition GetAttribute(AttributeDefinition definition) => this._configuration.Attributes.Single(a => a.Id == definition.Id);

    private void AddGrant(IContext context, Account account, AttributeDefinition status, DateTime? validUntil)
    {
        var grant = context.CreateNew<AccountAttributeGrant>();
        grant.Attribute = this.GetAttribute(status);
        grant.Value = 1;
        grant.ValidUntil = validUntil;
        account.AttributeGrants.Add(grant);
    }

    private async Task<string> SignInAsync()
        => (string)(await this._controller.SignInAsync("player", new OwnAccountPassword { Password = Password }, CancellationToken.None).ConfigureAwait(false))["stamp"]!;

    private async Task<JsonObject> LogOutOfGameAsync(string stamp)
        => await this._controller.LogOutOfGameAsync("player", new OwnAccountSession { Stamp = stamp }, CancellationToken.None).ConfigureAwait(false);

    private async Task<JsonObject> MoveToTownAsync(string stamp, string character)
        => await this._controller.MoveCharacterToTownAsync("player", new OwnAccountCharacter { Stamp = stamp, Character = character }, CancellationToken.None).ConfigureAwait(false);

    private void AddLorencia()
    {
        using var context = this._persistence.CreateNewContext();
        var lorencia = context.CreateNew<GameMapDefinition>();
        lorencia.Number = 0;
        lorencia.IsActive = true;
        lorencia.TerrainData = new byte[ushort.MaxValue + 3];
        var gate = context.CreateNew<ExitGate>();
        gate.Map = lorencia;
        gate.IsSpawnGate = true;
        (gate.X1, gate.X2, gate.Y1, gate.Y2) = (130, 130, 120, 120);
        lorencia.ExitGates.Add(gate);
        this._configuration.Maps.Add(lorencia);
    }

    private async Task<JsonObject> GetAsync(string stamp)
        => await this._controller.GetAsync("player", new OwnAccountSession { Stamp = stamp }, CancellationToken.None).ConfigureAwait(false);
}
