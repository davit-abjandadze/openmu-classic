// <copyright file="PlayerTelegramFarmTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.PlayerTelegram;

using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.AccountLinking;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;

/// <summary>
/// Tests for the buttons of the <see cref="PlayerTelegramBot"/>, which send a character back to its hunting grounds.
/// </summary>
[TestFixture]
public class PlayerTelegramFarmTests
{
    private const string Chat = "4242";
    private const string ForeignChat = "77";

    private readonly CharacterDiedEvent _died = new(1, DateTime.UtcNow, "Hero", "Gorgon", "Dungeon", true);

    private InMemoryPersistenceContextProvider _persistence = null!;
    private PlayerTelegramSettings _settings = null!;
    private AccountLinkService _links = null!;
    private PlayerTelegramBot _bot = null!;
    private PlayerTelegramFarm _farm = null!;
    private Mock<IGameServer> _gameServer = null!;
    private Mock<IGameServer> _otherGameServer = null!;
    private List<FarmReturnInfo> _infos = null!;
    private FarmReturnAnswer _answer;

    /// <summary>
    /// Creates two accounts, each one linked to its own chat, and two game servers. The hero was on the first one at last.
    /// </summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._persistence = new InMemoryPersistenceContextProvider();
        this._settings = new PlayerTelegramSettings { BotToken = "1:secret", SiteUrl = "https://mu.example.com/" };
        this._links = new AccountLinkService(this.CreateContext);
        this._infos =
        [
            new(1, "Hero", FarmCharacterState.NotInGame, null, DateTime.UtcNow, [new(0, "Dungeon", "Dungeon", 100, 50), new(3, "Best", "Tarkan", 180, 70)], false, 2, false, 3),
        ];
        this._answer = new(FarmReturnResult.Accepted, 0);
        this._gameServer = this.CreateGameServer(1);
        this._otherGameServer = this.CreateGameServer(0);
        var servers = new Mock<IServerProvider>();
        servers.Setup(s => s.Servers).Returns([Mock.Of<IManageableServer>(), this._otherGameServer.Object, this._gameServer.Object]);
        this._bot = new PlayerTelegramBot(this._persistence, servers.Object, this._settings, NullLogger<PlayerTelegramBot>.Instance);
        this._farm = new PlayerTelegramFarm(this._links, this.CreateContext, servers.Object, this._settings);
        await this.CreateAccountAsync("hero", "Hero", Chat).ConfigureAwait(false);
        await this.CreateAccountAsync("elf", "Elf", ForeignChat).ConfigureAwait(false);
    }

    /// <summary>
    /// Stops the bot.
    /// </summary>
    [TearDown]
    public void TearDown() => this._bot.Dispose();

    /// <summary>
    /// Tests that the message about a death has a button for each place, and one with which it can be bought.
    /// </summary>
    [Test]
    public async Task DeathMessageHasPlacesAsync()
    {
        var message = (await this._bot.GetMessageAsync(this._died).ConfigureAwait(false))!;

        Assert.That(message.Text, Does.StartWith("☠️ Hero died").And.Contain("Where should it go").And.Contain("Free returns left: 2").And.Not.Contain("Log in"));
        Assert.That(message.Buttons!.Select(button => (button.Text, button.Data, button.Url)), Is.EqualTo(new (string, string?, string?)[]
        {
            ("📍 Last place: Dungeon (100, 50)", "go:0:Hero", null),
            ("📍 Best – Tarkan (180, 70)", "go:3:Hero", null),
            ("🔒 Return by itself after a death", "au:1:Hero", null),
            ("💎 Unlock forever", null, "https://mu.example.com/account"),
        }));
        Assert.That(message.Buttons!.Where(button => button.Data is not null).Select(button => Encoding.UTF8.GetByteCount(button.Data!)), Is.All.LessThanOrEqualTo(64), "Telegram allows no more");
    }

    /// <summary>
    /// Tests that there is only one button for a saved place on which the character hunted at last.
    /// </summary>
    [Test]
    public void SamePlaceHasOneButton()
    {
        var info = this._infos[0] with { Places = [new(0, "Tarkan", "Tarkan", 180, 70), new(3, "Best", "Tarkan", 180, 70), new(4, "Tarkan", "Tarkan", 181, 70), new(5, "Same", "Tarkan", 180, 70)] };

        Assert.That(this._farm.GetButtons("en", info).Take(3).Select(button => (button.Text, button.Data)), Is.EqualTo(new (string, string?)[]
        {
            ("📍 Last place: Best – Tarkan (180, 70)", "go:0:Hero"),
            ("📍 Tarkan (181, 70)", "go:4:Hero"),
            ("🔒 Return by itself after a death", "au:1:Hero"),
        }));
    }

    /// <summary>
    /// Tests that an account which bought it sees no price, and is told when the character goes back by itself.
    /// </summary>
    [Test]
    public async Task UnlockedAccountSeesNoPriceAsync()
    {
        this._infos[0] = this._infos[0] with { IsUnlocked = true, IsAutomatic = true, FreeReturnsLeft = 0 };

        var message = (await this._bot.GetMessageAsync(this._died with { ReturnsInSeconds = 10 }).ConfigureAwait(false))!;

        Assert.That(message.Text, Does.Contain("by itself in 10 seconds").And.Not.Contain("Free returns").And.Not.Contain("Log in"));
        Assert.That(message.Buttons!.Select(button => button.Data), Is.EqualTo(new[] { "go:0:Hero", "go:3:Hero", "au:0:Hero" }));
    }

    /// <summary>
    /// Tests that the places are locked after the free returns, but still shown.
    /// </summary>
    [Test]
    public async Task UsedUpFreeReturnsLockPlacesAsync()
    {
        this._infos[0] = this._infos[0] with { FreeReturnsLeft = 0 };
        this._answer = new(FarmReturnResult.NotUnlocked, 0);

        var message = (await this._bot.GetMessageAsync(this._died).ConfigureAwait(false))!;
        Assert.That(message.Buttons!.Take(3).Select(button => button.Text), Is.All.StartsWith("🔒"));

        var result = await this._farm.PressAsync(Chat, "en", "go:0:Hero").ConfigureAwait(false);
        Assert.That(result.Notice, Does.Contain("Unlock Farm Return"));
        Assert.That((result.IsAlert, result.Buttons, result.Message), Is.EqualTo((true, default(IReadOnlyList<TelegramButton>), default(TelegramMessage))));
    }

    /// <summary>
    /// Tests that a message without a known place is the same as before, also when the game server fails.
    /// </summary>
    /// <param name="serverFails">If set to <c>true</c>, the game server fails.</param>
    [TestCase(true)]
    [TestCase(false)]
    public async Task MessageWithoutPlacesHasNoButtonsAsync(bool serverFails)
    {
        this._infos.Clear();
        if (serverFails)
        {
            this._gameServer.Setup(s => s.GetFarmReturnInfosAsync(It.IsAny<string>())).Throws<InvalidOperationException>();
        }

        var message = (await this._bot.GetMessageAsync(this._died).ConfigureAwait(false))!;

        Assert.That(message.Buttons, Is.Null.Or.Empty);
        Assert.That(message.Text, Does.EndWith("Log in to go on."));
    }

    /// <summary>
    /// Tests that only the messages after which the character stands still have buttons.
    /// </summary>
    /// <param name="outcome">The outcome of the restart.</param>
    /// <param name="hasButtons">If set to <c>true</c>, there are buttons.</param>
    [TestCase(RestartOutcome.NotReturned, true)]
    [TestCase(RestartOutcome.ReturnedWithoutHunting, true)]
    [TestCase(RestartOutcome.Returned, false)]
    [TestCase(RestartOutcome.HuntingGoesOn, false)]
    public async Task RestartMessageHasButtonsAsync(RestartOutcome outcome, bool hasButtons)
    {
        var message = await this._bot.GetMessageAsync(new CharacterAfterRestartEvent(1, DateTime.UtcNow, "Hero", outcome)).ConfigureAwait(false);
        Assert.That(message!.Buttons is { Count: > 0 }, Is.EqualTo(hasButtons));
    }

    /// <summary>
    /// Tests that a pressed button sends the character to the place, on the game server on which it was, and that it can't be pressed twice.
    /// </summary>
    [Test]
    public async Task ButtonSendsCharacterBackAsync()
    {
        var result = await this._farm.PressAsync(Chat, "en", "go:3:Hero").ConfigureAwait(false);

        this._gameServer.Verify(s => s.ReturnToFarmAsync("hero", "Hero", 3, false), Times.Once);
        this._otherGameServer.Verify(s => s.ReturnToFarmAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
        Assert.That(result.Notice, Does.StartWith("It's walking to its spot"));
        Assert.That(result.Buttons, Is.Empty);

        this._answer = new(FarmReturnResult.Accepted, 55);
        Assert.That((await this._farm.PressAsync(Chat, "en", "go:3:Hero").ConfigureAwait(false)).Notice, Does.Contain("55 seconds"));
    }

    /// <summary>
    /// Tests that nobody can move a character of another player, neither with a changed button nor with one of an old message.
    /// </summary>
    /// <param name="chat">The chat.</param>
    /// <param name="data">The data of the button.</param>
    [TestCase(ForeignChat, "go:0:Hero")]
    [TestCase("13", "go:0:Hero")]
    [TestCase(Chat, "go:0:Elf")]
    [TestCase(Chat, "go:0:Nobody")]
    [TestCase(Chat, "go:x:Hero")]
    [TestCase(Chat, "go:-1:Hero")]
    [TestCase(Chat, "xx:0:Hero")]
    [TestCase(Chat, "go")]
    [TestCase(Chat, "")]
    public async Task ForeignOrBrokenButtonDoesNothingAsync(string chat, string data)
    {
        this._infos.Add(this._infos[0] with { CharacterName = "Elf" });

        // The game server asks for the login name, so it would give the information of the own account only.
        this._gameServer.Setup(s => s.GetFarmReturnInfosAsync("elf")).ReturnsAsync([this._infos[1]]);

        var result = await this._farm.PressAsync(chat, "en", data).ConfigureAwait(false);

        Assert.That(result.Notice, Does.Contain("no longer valid"));
        Assert.That(result.Buttons, Is.Empty);
        this.VerifyNothingHappened();
    }

    /// <summary>
    /// Tests that a character which hunts already is only moved after another question.
    /// </summary>
    [Test]
    public async Task HuntingCharacterIsMovedAfterQuestionAsync()
    {
        this._infos[0] = this._infos[0] with { State = FarmCharacterState.Hunting, MapName = "Atlans" };
        this._answer = new(FarmReturnResult.AlreadyHunting, 0);

        var question = (await this._farm.PressAsync(Chat, "en", "go:3:Hero").ConfigureAwait(false)).Message!;
        Assert.That(question.Text, Does.Contain("Hero").And.Contain("Atlans"));
        Assert.That(question.Buttons!.Single().Data, Is.EqualTo("mv:3:Hero"));

        this._answer = new(FarmReturnResult.Accepted, 0);
        await this._farm.PressAsync(Chat, "en", question.Buttons!.Single().Data!).ConfigureAwait(false);
        this._gameServer.Verify(s => s.ReturnToFarmAsync("hero", "Hero", 3, true), Times.Once);
    }

    /// <summary>
    /// Tests that the button for the automatic return shows the new state, and what is missing when it isn't bought.
    /// </summary>
    [Test]
    public async Task AutomaticReturnIsSwitchedAsync()
    {
        Assert.That((await this._farm.PressAsync(Chat, "en", "au:1:Hero").ConfigureAwait(false)).Notice, Does.Contain("Unlock Farm Return"));

        this._infos[0] = this._infos[0] with { IsUnlocked = true };
        this._gameServer.Setup(s => s.SetAutomaticFarmReturnAsync("hero", "Hero", It.IsAny<bool>())).ReturnsAsync(true);
        var on = await this._farm.PressAsync(Chat, "en", "au:1:Hero").ConfigureAwait(false);
        Assert.That(on.Buttons!.Last() is { Data: "au:0:Hero" } button && button.Text.Contains("on ✅"), Is.True);
        var off = await this._farm.PressAsync(Chat, "en", "au:0:Hero").ConfigureAwait(false);
        Assert.That(off.Buttons!.Last().Data, Is.EqualTo("au:1:Hero"));
        this._gameServer.Verify(s => s.SetAutomaticFarmReturnAsync("hero", "Hero", true), Times.Exactly(2));
        this._gameServer.Verify(s => s.SetAutomaticFarmReturnAsync("hero", "Hero", false), Times.Once);
    }

    /// <summary>
    /// Tests that a chat can't keep the server busy with a button, without a consequence for the others.
    /// </summary>
    [Test]
    public async Task ManyPressesAreRefusedAsync()
    {
        for (var i = 0; i < 20; i++)
        {
            await this._farm.PressAsync(Chat, "en", "go:0:Hero").ConfigureAwait(false);
        }

        Assert.That((await this._farm.PressAsync(Chat, "en", "go:0:Hero").ConfigureAwait(false)).Notice, Does.StartWith("Too many"));
        this._gameServer.Verify(s => s.ReturnToFarmAsync("hero", "Hero", 0, false), Times.Exactly(20));
        Assert.That((await this._farm.PressAsync(ForeignChat, "en", "go").ConfigureAwait(false)).Notice, Does.Not.StartWith("Too many"));
    }

    /// <summary>
    /// Tests that a stopped game server isn't asked.
    /// </summary>
    [Test]
    public async Task StoppedServerIsNotAskedAsync()
    {
        this._gameServer.Setup(s => s.ServerState).Returns(ServerState.Stopped);
        this._otherGameServer.Setup(s => s.ServerState).Returns(ServerState.Stopped);

        Assert.That((await this._farm.PressAsync(Chat, "en", "go:0:Hero").ConfigureAwait(false)).Notice, Does.Contain("Try again in a minute"));
        this.VerifyNothingHappened();
    }

    /// <summary>
    /// Tests that who pressed a button gets the result although the messages about deaths are off, but not the result of an automatic return.
    /// </summary>
    [Test]
    public async Task ResultIsAlwaysSentAsync()
    {
        using (var context = this.CreateContext())
        {
            var accountId = (await context.GetAccountIdByCharacterNameAsync("Hero").ConfigureAwait(false))!.Value;
            await this._links.SetNotificationAsync(accountId, AccountLinkService.TelegramProvider, AccountNotificationTypes.CharacterDied, false).ConfigureAwait(false);
        }

        var returned = new CharacterReturnedToFarmEvent(1, DateTime.UtcNow, "Hero", "Best", FarmReturnResult.Returned, 0, false);
        Assert.That((await this._bot.GetMessageAsync(returned).ConfigureAwait(false))!.Text, Does.StartWith("✅ Hero arrived at its spot and started hunting").And.Contain("Best").And.Contain("Free returns left: 2"));
        Assert.That(await this._bot.GetMessageAsync(returned with { IsAutomatic = true }).ConfigureAwait(false), Is.Null);
        Assert.That(await this._bot.GetMessageAsync(new OfflineSessionEndedEvent(1, DateTime.UtcNow, "Hero", OfflineSessionEndReason.TimeOver)).ConfigureAwait(false), Is.Null);

        var failed = (await this._bot.GetMessageAsync(returned with { Result = FarmReturnResult.NotEnoughZen, Value = 12500 }).ConfigureAwait(false))!;
        Assert.That(failed.Text, Does.Contain("didn't get to its spot: Best").And.Contain("12,500"));
        Assert.That(failed.Buttons, Is.Not.Empty, "another place may be possible");
    }

    /// <summary>
    /// Tests the command which shows where the characters are, the last one first.
    /// </summary>
    [Test]
    public async Task CommandShowsCharactersAsync()
    {
        this._infos.Add(this._infos[0] with { CharacterName = "Second", State = FarmCharacterState.Hunting, MapName = "Atlans", SeenAtUtc = DateTime.UtcNow.AddMinutes(5), Places = [this._infos[0].Places[0]] });
        this._infos.Add(this._infos[0] with { CharacterName = "Third", Places = [] });

        var messages = await this._farm.GetStatusAsync(Chat).ConfigureAwait(false);

        Assert.That(messages.Select(message => message.Text.Split('\n')[..2]), Is.EqualTo(new[]
        {
            new[] { "👤 Second", "⚔️ Hunting. Map: Atlans" },
            ["👤 Hero", "💤 Not in the game"],
        }));
        Assert.That(messages.Select(message => message.Text.Contains("/addspot name")), Is.EqualTo(new[] { true, false }), "the hint is only for those who saved nothing");
        Assert.That(messages.Select(message => message.Buttons!.Count), Is.EqualTo(new[] { 3, 4 }));

        this._infos.Clear();
        Assert.That((await this._farm.GetStatusAsync(Chat).ConfigureAwait(false)).Single().Text, Does.Contain("/addspot name"));
        Assert.That(await this._farm.GetStatusAsync("13").ConfigureAwait(false), Is.Empty, "the usual help is shown");
    }

    /// <summary>
    /// Tests that a chat with two accounts sees the characters of both, and that a button changes only the account of its character.
    /// </summary>
    [Test]
    public async Task AccountsOfChatAreSeparateAsync()
    {
        this._infos[0] = this._infos[0] with { IsUnlocked = true, IsAutomatic = true };
        await this.LinkSecondAccountAsync().ConfigureAwait(false);

        var messages = await this._farm.GetStatusAsync(Chat).ConfigureAwait(false);
        Assert.That(messages.Select(message => message.Text.Split('\n')[0]), Is.EqualTo(new[] { "👤 Hero", "👤 Second" }));
        Assert.That(messages[0].Buttons!.Last().Text, Is.EqualTo("🔁 Returns by itself: on ✅"));
        Assert.That(messages[1].Buttons!.Single(button => button.Data?.StartsWith("au:") is true).Text, Is.EqualTo("🔒 Return by itself after a death"), "it's only bought and turned on for the other account");
        Assert.That(messages[0].Text, Does.Not.Contain("separately"));
        Assert.That(messages[1].Text, Does.Contain("Free returns left: 3").And.Contain("separately").And.Contain("the account of Second"));

        Assert.That((await this._farm.PressAsync(Chat, "en", "au:1:Second").ConfigureAwait(false)).Notice, Does.Contain("isn't unlocked for the account of Second").And.Length.LessThanOrEqualTo(200));
        await this._farm.PressAsync(Chat, "en", "go:0:Second").ConfigureAwait(false);
        this._gameServer.Verify(s => s.SetAutomaticFarmReturnAsync("second", "Second", true), Times.Once);
        this._gameServer.Verify(s => s.SetAutomaticFarmReturnAsync("hero", It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
        this._gameServer.Verify(s => s.ReturnToFarmAsync("second", "Second", 0, false), Times.Once);
        this._gameServer.Verify(s => s.ReturnToFarmAsync("hero", It.IsAny<string>(), It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
    }

    /// <summary>
    /// Tests that one of many characters is chosen first, so that none of them is missing, and that the characters of one account can be shown alone.
    /// </summary>
    [Test]
    public async Task OneOfManyCharactersIsChosenAsync()
    {
        this._infos[0] = this._infos[0] with { IsUnlocked = true, IsAutomatic = true, State = FarmCharacterState.Hunting, MapName = "Atlans", SeenAtUtc = DateTime.UtcNow.AddHours(1) };
        this._infos.AddRange(Enumerable.Range(1, 4).Select(i => this._infos[0] with { CharacterName = "Hero" + i, IsAutomatic = false, SeenAtUtc = DateTime.UtcNow.AddMinutes(-i) }));
        Assert.That(await this._farm.GetStatusAsync(Chat).ConfigureAwait(false), Has.Count.EqualTo(5));
        await this.LinkSecondAccountAsync().ConfigureAwait(false);

        var overview = (await this._farm.GetStatusAsync(Chat).ConfigureAwait(false)).Single();
        Assert.That(overview.Buttons!.Select(button => button.Text).ToList(), Has.Count.EqualTo(6).And.Contains("Second · 💤 Not in the game"));
        Assert.That(overview.Buttons![0].Text, Is.EqualTo("Hero · ⚔️ Hunting. Map: Atlans · 🔁"));
        var chosen = (await this._farm.PressAsync(Chat, "en", overview.Buttons!.Single(button => button.Text.StartsWith("Second")).Data!).ConfigureAwait(false)).Message!;
        Assert.That(chosen.Text, Does.StartWith("👤 Second"));
        Assert.That(chosen.Buttons![0].Data, Is.EqualTo("go:0:Second"));

        var links = await this._links.GetLinksByUserNameAsync(AccountLinkService.TelegramProvider, Chat).ConfigureAwait(false);
        var second = PlayerTelegramFarm.CreateAccountData(links.Single(link => link.CharacterName == "Second"));
        var hero = PlayerTelegramFarm.CreateAccountData(links.Single(link => link.CharacterName == "Hero"));
        Assert.That(Encoding.UTF8.GetByteCount(second), Is.LessThanOrEqualTo(64), "Telegram allows no more");
        Assert.That((await this._farm.PressAsync(Chat, "en", second).ConfigureAwait(false)).Message!.Text, Does.StartWith("👤 Second"));
        Assert.That((await this._farm.PressAsync(Chat, "en", hero).ConfigureAwait(false)).Message!.Buttons, Has.Count.EqualTo(5));
        var foreign = await this._farm.PressAsync(ForeignChat, "en", hero).ConfigureAwait(false);
        Assert.That((foreign.Notice, foreign.Message), Is.EqualTo((PlayerTelegramTexts.Get("en", "OldButton"), default(TelegramMessage))));
        this.VerifyNothingHappened();
    }

    /// <summary>
    /// Tests that each language has a text for each result, state and reason, and that no number is missing in it.
    /// </summary>
    [Test]
    public void EveryTextExists()
    {
        foreach (var language in PlayerTelegramTexts.Languages)
        {
            var texts = Enum.GetValues<FarmReturnResult>().Except([FarmReturnResult.Accepted, FarmReturnResult.Returned]).Select(result => PlayerTelegramFarm.GetReason(language, result, 4321))
                .Concat(Enum.GetValues<FarmCharacterState>().Select(state => PlayerTelegramTexts.Get(language, $"State_{state}", "Tarkan")))
                .Concat(Enum.GetValues<OfflineSessionEndReason>().Select(reason => PlayerTelegramTexts.Get(language, $"SessionEnded_{reason}", "Hero")))
                .ToList();
            Assert.That(texts, Is.Unique.And.All.Length.GreaterThan(5).And.All.Not.Contains("_").And.All.Not.Contains("{"));
            Assert.That(PlayerTelegramFarm.GetReason(language, FarmReturnResult.LevelTooLow, 4321), Does.Contain("4,321"));
            Assert.That(PlayerTelegramFarm.GetReason(language, FarmReturnResult.NotEnoughZen, 4321), Does.Contain("4,321"));
        }
    }

    /// <summary>
    /// Tests that Telegram accepts the buttons: there is no link to an address which isn't public.
    /// </summary>
    /// <param name="siteUrl">The address of the website.</param>
    /// <param name="hasLink">If set to <c>true</c>, there is a link.</param>
    [TestCase("https://mu.example.com", true)]
    [TestCase("http://localhost:8080", false)]
    [TestCase("http://127.0.0.1:8080", false)]
    public void LinkIsPublic(string siteUrl, bool hasLink)
    {
        this._settings.SiteUrl = siteUrl;
        Assert.That(this._farm.GetButtons("en", this._infos[0]).Any(button => button.Url is not null), Is.EqualTo(hasLink));
    }

    /// <summary>
    /// Tests with a copy of the Telegram API that a message is sent with its buttons, and that a pressed one is answered and removed.
    /// </summary>
    [Test]
    public async Task BotAnswersButtonAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var cancellationToken = timeout.Token;
        var calls = new ConcurrentQueue<(string Method, JsonNode Body)>();
        var updates = new ConcurrentQueue<object>();
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var telegram = builder.Build();
        telegram.MapPost("/bot1:secret/{method}", async (string method, HttpRequest request) =>
        {
            var body = await JsonNode.ParseAsync(request.Body, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (method != "getUpdates")
            {
                calls.Enqueue((method, body!));
                return Results.Json(new { ok = true, result = new { username = "old_mu_bot" } });
            }

            Assert.That(body!["allowed_updates"]!.AsArray().Select(entry => (string?)entry), Is.EqualTo(new[] { "message", "callback_query" }));
            if (updates.TryDequeue(out var update))
            {
                return Results.Json(new { ok = true, result = new[] { update } });
            }

            await Task.Delay(50, cancellationToken).ConfigureAwait(false);
            return Results.Json(new { ok = true, result = Array.Empty<object>() });
        });
        await telegram.StartAsync(cancellationToken).ConfigureAwait(false);
        this._settings.ApiUrl = telegram.Urls.Single();
        await this._bot.StartAsync(cancellationToken).ConfigureAwait(false);

        await this._bot.OnGameEventAsync(this._died).ConfigureAwait(false);
        var message = await WaitForAsync("sendMessage", 1).ConfigureAwait(false);
        var keyboard = message["reply_markup"]!["inline_keyboard"]!.AsArray();
        Assert.That(keyboard, Has.Count.EqualTo(4));
        Assert.That(keyboard[0]!.ToJsonString(), Is.EqualTo(new JsonArray(new JsonObject { ["text"] = "📍 Last place: Dungeon (100, 50)", ["callback_data"] = "go:0:Hero" }).ToJsonString()));
        Assert.That(((JsonObject)keyboard[3]![0]!).Select(property => property.Key), Is.EqualTo(new[] { "text", "url" }));

        // A button in a group isn't answered.
        updates.Enqueue(CreatePress(1, "group", "go:0:Hero"));
        updates.Enqueue(CreatePress(2, "private", (string)keyboard[0]![0]!["callback_data"]!));
        var answer = await WaitForAsync("answerCallbackQuery", 1).ConfigureAwait(false);
        Assert.That((string?)answer["callback_query_id"], Is.EqualTo("press-2"));
        Assert.That((bool?)answer["show_alert"], Is.False);
        var edit = await WaitForAsync("editMessageReplyMarkup", 1).ConfigureAwait(false);
        Assert.That(((string?)edit["chat_id"], (int?)edit["message_id"]), Is.EqualTo((Chat, 900)));
        Assert.That(edit["reply_markup"]!["inline_keyboard"]!.AsArray(), Is.Empty);

        await this._bot.OnGameEventAsync(new CharacterReturnedToFarmEvent(1, DateTime.UtcNow, "Hero", "Dungeon", FarmReturnResult.Returned, 0, false)).ConfigureAwait(false);
        Assert.That((string?)(await WaitForAsync("sendMessage", 2).ConfigureAwait(false))["text"], Does.StartWith("✅ Hero arrived at its spot and started hunting"));

        updates.Enqueue(new { update_id = 3, message = new { chat = new { id = long.Parse(Chat), type = "private" }, from = new { language_code = "en" }, text = "/farm" } });
        Assert.That((string?)(await WaitForAsync("sendMessage", 3).ConfigureAwait(false))["text"], Does.StartWith("👤 Hero"));
        this._gameServer.Verify(s => s.ReturnToFarmAsync("hero", "Hero", 0, false), Times.Once);

        await this._bot.StopAsync(cancellationToken).ConfigureAwait(false);

        async Task<JsonNode> WaitForAsync(string method, int count)
        {
            while (calls.Count(call => call.Method == method) < count)
            {
                await Task.Delay(20, cancellationToken).ConfigureAwait(false);
            }

            return calls.Where(call => call.Method == method).ElementAt(count - 1).Body;
        }
    }

    private static object CreatePress(int id, string chatType, string data) => new
    {
        update_id = id,
        callback_query = new { id = "press-" + id, data, from = new { language_code = "en" }, message = new { message_id = 900, chat = new { id = long.Parse(Chat), type = chatType } } },
    };

    private void VerifyNothingHappened()
    {
        foreach (var server in new[] { this._gameServer, this._otherGameServer })
        {
            server.Verify(s => s.ReturnToFarmAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
            server.Verify(s => s.SetAutomaticFarmReturnAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
        }
    }

    /// <summary>
    /// Links another account to the chat of the hero. It didn't buy the return.
    /// </summary>
    private async Task LinkSecondAccountAsync()
    {
        var info = this._infos[0] with { CharacterName = "Second", State = FarmCharacterState.NotInGame, MapName = null, IsUnlocked = false, IsAutomatic = false, FreeReturnsLeft = 3, SeenAtUtc = DateTime.UtcNow.AddDays(-1) };
        this._gameServer.Setup(s => s.GetFarmReturnInfosAsync("second")).ReturnsAsync([info]);
        await this.CreateAccountAsync("second", "Second", Chat).ConfigureAwait(false);
    }

    private Mock<IGameServer> CreateGameServer(byte id)
    {
        var server = new Mock<IGameServer>();
        server.Setup(s => s.Id).Returns(id);
        server.Setup(s => s.ServerState).Returns(ServerState.Started);
        server.Setup(s => s.GetFarmReturnInfosAsync(It.IsAny<string>())).ReturnsAsync([]);
        server.Setup(s => s.GetFarmReturnInfosAsync("hero")).ReturnsAsync(() => [.. this._infos]);
        server.Setup(s => s.ReturnToFarmAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<bool>())).ReturnsAsync(() => this._answer);
        return server;
    }

    private IPlayerContext CreateContext() => this._persistence.CreateNewPlayerContext(new GameConfiguration());

    private async Task CreateAccountAsync(string loginName, string characterName, string chat)
    {
        using var context = this.CreateContext();
        var account = context.CreateNew<Account>();
        account.LoginName = loginName;
        var character = context.CreateNew<Character>();
        character.Name = characterName;
        account.Characters.Add(character);
        await context.SaveChangesAsync().ConfigureAwait(false);
        var code = await this._links.CreateCodeAsync(account.GetId(), AccountLinkService.TelegramProvider, characterName).ConfigureAwait(false);
        await new PlayerTelegramCommands(this._links, this._settings).ExecuteAsync(chat, "en", "/start " + PlayerTelegramCommands.CreateStartParameter(code, "en")).ConfigureAwait(false);
    }
}
