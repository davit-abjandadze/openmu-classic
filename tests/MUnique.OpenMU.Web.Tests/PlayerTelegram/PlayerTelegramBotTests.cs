// <copyright file="PlayerTelegramBotTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.PlayerTelegram;

using System.Collections.Concurrent;
using System.Resources;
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
/// Tests for the <see cref="PlayerTelegramBot"/> and its <see cref="PlayerTelegramCommands"/>.
/// </summary>
[TestFixture]
public class PlayerTelegramBotTests
{
    private const string Chat = "4242";

    private InMemoryPersistenceContextProvider _persistence = null!;
    private PlayerTelegramSettings _settings = null!;
    private AccountLinkService _links = null!;
    private PlayerTelegramCommands _commands = null!;
    private PlayerTelegramBot _bot = null!;
    private Guid _heroAccount;
    private Guid _elfAccount;

    /// <summary>
    /// Creates two accounts.
    /// </summary>
    [SetUp]
    public async Task SetUpAsync()
    {
        this._persistence = new InMemoryPersistenceContextProvider();
        this._settings = new PlayerTelegramSettings { BotToken = "1:secret", SiteUrl = "https://mu.example.com/" };
        this._links = new AccountLinkService(this.CreateContext);
        this._commands = new PlayerTelegramCommands(this._links, this._settings);
        this._bot = new PlayerTelegramBot(this._persistence, Mock.Of<IServerProvider>(servers => servers.Servers == new List<IManageableServer>()), this._settings, NullLogger<PlayerTelegramBot>.Instance);
        this._heroAccount = await this.CreateAccountAsync("hero", "Hero").ConfigureAwait(false);
        this._elfAccount = await this.CreateAccountAsync("elf", "Elf").ConfigureAwait(false);
    }

    /// <summary>
    /// Stops the bot.
    /// </summary>
    [TearDown]
    public void TearDown() => this._bot.Dispose();

    /// <summary>
    /// Tests that the link of the website links the account in its language and turns the messages on.
    /// </summary>
    /// <param name="language">The language of the website.</param>
    /// <param name="expected">The expected message.</param>
    [TestCase("ka", "☠️ Hero მოკვდა.\nრუკა: Dungeon\nმოკლა: Gorgon")]
    [TestCase("ru", "☠️ Hero: персонаж погиб.\nКарта: Dungeon\nКто убил: Gorgon")]
    [TestCase("en", "☠️ Hero died.\nMap: Dungeon\nKilled by: Gorgon")]
    [TestCase("xx", "☠️ Hero died.\nMap: Dungeon\nKilled by: Gorgon")]
    public async Task LinkOfWebsiteTurnsMessagesOnAsync(string language, string expected)
    {
        var died = new CharacterDiedEvent(0, DateTime.UtcNow, "Hero", "Gorgon", "Dungeon", false);
        Assert.That(await this._bot.GetMessageAsync(died).ConfigureAwait(false), Is.Null);

        var parameter = await this.CreateParameterAsync(this._heroAccount, "Hero", language).ConfigureAwait(false);
        Assert.That(parameter, Does.Match("^[A-Za-z0-9_-]{1,64}$"), "Telegram allows nothing else");
        var answer = await this._commands.ExecuteAsync(Chat, "de", "/start " + parameter).ConfigureAwait(false);

        Assert.That(answer.Text, Does.Contain("Hero"));
        Assert.That((await this._bot.GetMessageAsync(died).ConfigureAwait(false))?.Text.ReplaceLineEndings("\n"), Is.EqualTo(expected));
        Assert.That((await this._bot.GetMessageAsync(died).ConfigureAwait(false))?.ChatId, Is.EqualTo(Chat));
        Assert.That(await this._bot.GetMessageAsync(died with { CharacterName = "Elf" }).ConfigureAwait(false), Is.Null);
    }

    /// <summary>
    /// Tests that there is a message in each language for every outcome of a restart, and that all languages have the same texts.
    /// </summary>
    [Test]
    public async Task EveryTextExistsInEachLanguageAsync()
    {
        foreach (var language in PlayerTelegramTexts.Languages)
        {
            await this.LinkAsync(this._heroAccount, "Hero", language).ConfigureAwait(false);
            var texts = new List<string>();
            foreach (var outcome in Enum.GetValues<RestartOutcome>())
            {
                texts.Add((await this._bot.GetMessageAsync(new CharacterAfterRestartEvent(0, DateTime.UtcNow, "Hero", outcome)).ConfigureAwait(false))!.Text);
            }

            texts.Add((await this._bot.GetMessageAsync(new CharacterDiedEvent(0, DateTime.UtcNow, "Hero", null, "Dungeon", true)).ConfigureAwait(false))!.Text);
            texts.Add((await this._bot.GetMessageAsync(new CharacterReachedMaximumLevelEvent(0, DateTime.UtcNow, "Hero", 400, true)).ConfigureAwait(false))!.Text);
            Assert.That(texts, Is.Unique.And.All.Contains("Hero"));
        }

        var resources = new ResourceManager("MUnique.OpenMU.Web.AdminPanel.Operations.Properties.PlayerTelegram", typeof(PlayerTelegramTexts).Assembly);
        var names = PlayerTelegramTexts.Languages.Select(language => resources
            .GetResourceSet(language == "en" ? System.Globalization.CultureInfo.InvariantCulture : System.Globalization.CultureInfo.GetCultureInfo(language), true, false)!
            .Cast<System.Collections.DictionaryEntry>().Select(entry => (string)entry.Key).Order().ToList()).ToList();
        Assert.That(names[1], Is.EqualTo(names[0]));
        Assert.That(names[2], Is.EqualTo(names[0]));
        Assert.That(PlayerTelegramCommands.Commands.Select(command => "Command_" + command), Is.SubsetOf(names[0]));
    }

    /// <summary>
    /// Tests that a code works once, also typed by hand, and that a wrong one changes nothing.
    /// </summary>
    [Test]
    public async Task CodeWorksOnceAsync()
    {
        var code = await this._links.CreateCodeAsync(this._heroAccount, AccountLinkService.TelegramProvider, "Hero").ConfigureAwait(false);

        Assert.That((await this._commands.ExecuteAsync(Chat, "ru", "/start " + code.ToLowerInvariant()).ConfigureAwait(false)).Text, Does.StartWith("✅ Готово"));
        Assert.That((await this._commands.ExecuteAsync("77", "ka", "/start " + code).ConfigureAwait(false)).Text, Does.Contain("https://mu.example.com/ka/account"));

        Assert.That((await this._links.GetLinkAsync(this._heroAccount, AccountLinkService.TelegramProvider).ConfigureAwait(false))?.ExternalUserName, Is.EqualTo(Chat));
    }

    /// <summary>
    /// Tests that a chat can't try out many codes.
    /// </summary>
    [Test]
    public async Task ManyWrongCodesAreRefusedAsync()
    {
        for (var i = 0; i < 10; i++)
        {
            await this._commands.ExecuteAsync(Chat, "en", "/start AAAA-AAAA").ConfigureAwait(false);
        }

        await this.LinkAsync(this._heroAccount, "Hero", "en").ConfigureAwait(false);
        Assert.That(await this._links.GetLinkAsync(this._heroAccount, AccountLinkService.TelegramProvider).ConfigureAwait(false), Is.Null);

        await this.LinkAsync(this._elfAccount, "Elf", "en", "77").ConfigureAwait(false);
        Assert.That(await this._links.GetLinkAsync(this._elfAccount, AccountLinkService.TelegramProvider).ConfigureAwait(false), Is.Not.Null, "another chat isn't affected");
    }

    /// <summary>
    /// Tests that the message about the maximum level names the character, and the reset only if it's possible.
    /// </summary>
    /// <param name="language">The language of the website.</param>
    /// <param name="canReset">If set to <c>true</c>, the character can make a reset.</param>
    /// <param name="expected">The expected message.</param>
    [TestCase("ka", true, "🎉 თქვენი პერსონაჟი Hero უკვე 400 ლეველია!\nშეგიძლიათ რესეტის გაკეთება.")]
    [TestCase("ka", false, "🎉 თქვენი პერსონაჟი Hero უკვე 400 ლეველია!")]
    [TestCase("ru", true, "🎉 Ваш персонаж Hero достиг 400 уровня!\nМожно делать ресет.")]
    [TestCase("en", true, "🎉 Your character Hero is level 400!\nYou can make a reset.")]
    public async Task MaximumLevelIsToldAsync(string language, bool canReset, string expected)
    {
        var reached = new CharacterReachedMaximumLevelEvent(0, DateTime.UtcNow, "Hero", 400, canReset);
        Assert.That(await this._bot.GetMessageAsync(reached).ConfigureAwait(false), Is.Null);
        await this.LinkAsync(this._heroAccount, "Hero", language).ConfigureAwait(false);

        var message = (await this._bot.GetMessageAsync(reached).ConfigureAwait(false))!;
        Assert.That((message.ChatId, message.Text), Is.EqualTo((Chat, expected)));

        await this._links.SetNotificationAsync(this._heroAccount, AccountLinkService.TelegramProvider, AccountNotificationTypes.MaximumLevelReached, false).ConfigureAwait(false);
        Assert.That(await this._bot.GetMessageAsync(reached).ConfigureAwait(false), Is.Null);
    }

    /// <summary>
    /// Tests that a chat with one account turns the messages on and off at once, by a command or a button, and unlinks it without a question.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="type">The type of the messages.</param>
    [TestCase("death", AccountNotificationTypes.CharacterDied)]
    [TestCase("restart", AccountNotificationTypes.ServerRestart)]
    [TestCase("level", AccountNotificationTypes.MaximumLevelReached)]
    public async Task ChatWithOneAccountAsync(string command, AccountNotificationTypes type)
    {
        await this.LinkAsync(this._heroAccount, "Hero", "en").ConfigureAwait(false);

        var answer = await this._commands.ExecuteAsync(Chat, "en", "/" + command).ConfigureAwait(false);
        Assert.That((await this.GetTypesAsync().ConfigureAwait(false)).Hero, Is.EqualTo(PlayerTelegramCommands.AllTypes & ~type));
        var button = answer.Buttons!.Single(b => b.Text.Contains("off ❌"));

        var pressed = await this._commands.PressAsync(Chat, "en", button.Data!).ConfigureAwait(false);
        Assert.That((await this.GetTypesAsync().ConfigureAwait(false)).Hero, Is.EqualTo(PlayerTelegramCommands.AllTypes));
        Assert.That(pressed.Notice, Does.EndWith("on ✅"));
        Assert.That(pressed.Buttons!.Count(b => b.Text.EndsWith("on ✅")), Is.EqualTo(3));

        Assert.That((await this._commands.ExecuteAsync(Chat, "en", "/stop").ConfigureAwait(false)).Text, Does.StartWith("You get no more messages."));
        Assert.That((await this.GetTypesAsync().ConfigureAwait(false)).Hero, Is.Null);
        Assert.That((await this._commands.ExecuteAsync(Chat, "ka-GE", "/status").ConfigureAwait(false)).Text, Does.StartWith("გამარჯობა"));
    }

    /// <summary>
    /// Tests that a player with two accounts gets the messages of both in one chat, and that each account has its own settings.
    /// </summary>
    [Test]
    public async Task AccountsOfChatAreSeparateAsync()
    {
        await this.LinkAsync(this._heroAccount, "Hero", "en").ConfigureAwait(false);
        var linked = await this.LinkAsync(this._elfAccount, "Elf", "en").ConfigureAwait(false);
        Assert.That(linked.Text, Does.Contain("This chat now has 2 accounts"));

        // The overview leads to the buttons of one account.
        var status = await this._commands.ExecuteAsync(Chat, "en", "/status").ConfigureAwait(false);
        Assert.That(status.Text, Does.Contain("👤 Elf: ☠️ ✅  🔄 ✅  🎉 ✅\n👤 Hero: ☠️ ✅  🔄 ✅  🎉 ✅"));
        Assert.That(status.Buttons!.Select(b => b.Text), Is.EqualTo(new[] { "⚙️ Elf", "⚙️ Hero" }));
        var hero = (await this._commands.PressAsync(Chat, "en", status.Buttons![1].Data!).ConfigureAwait(false)).Message!;
        Assert.That(hero.Text, Does.StartWith("👤 Hero"));

        var death = hero.Buttons!.Single(b => b.Text.StartsWith("☠️"));
        var pressed = await this._commands.PressAsync(Chat, "en", death.Data!).ConfigureAwait(false);
        Assert.That(pressed.Buttons!.Single(b => b.Text.StartsWith("☠️")).Text, Is.EqualTo("☠️ Death: off ❌"));
        Assert.That(await this.GetTypesAsync().ConfigureAwait(false), Is.EqualTo((PlayerTelegramCommands.AllTypes & ~AccountNotificationTypes.CharacterDied, PlayerTelegramCommands.AllTypes)));
        var died = new CharacterDiedEvent(0, DateTime.UtcNow, "Hero", null, "Dungeon", false);
        Assert.That(await this._bot.GetMessageAsync(died).ConfigureAwait(false), Is.Null);
        Assert.That(await this._bot.GetMessageAsync(died with { CharacterName = "Elf" }).ConfigureAwait(false), Is.Not.Null);

        // A button which was pressed already doesn't turn it on again.
        await this._commands.PressAsync(Chat, "en", death.Data!).ConfigureAwait(false);
        Assert.That((await this.GetTypesAsync().ConfigureAwait(false)).Hero, Is.EqualTo(PlayerTelegramCommands.AllTypes & ~AccountNotificationTypes.CharacterDied));
    }

    /// <summary>
    /// Tests that a command asks for the account when there are several, and that it can still be done for all of them.
    /// </summary>
    [Test]
    public async Task CommandAsksForAccountAsync()
    {
        await this.LinkAsync(this._heroAccount, "Hero", "en").ConfigureAwait(false);
        await this.LinkAsync(this._elfAccount, "Elf", "en").ConfigureAwait(false);

        var list = await this._commands.ExecuteAsync(Chat, "en", "/level").ConfigureAwait(false);
        Assert.That(await this.GetTypesAsync().ConfigureAwait(false), Is.EqualTo((PlayerTelegramCommands.AllTypes, PlayerTelegramCommands.AllTypes)), "nothing is chosen yet");
        Assert.That(list.Text, Does.StartWith("🎉 Level 400"));
        Assert.That(list.Buttons!.Select(b => b.Text), Is.EqualTo(new[] { "👤 Elf: on ✅", "👤 Hero: on ✅", "Turn off for all" }));

        var without = PlayerTelegramCommands.AllTypes & ~AccountNotificationTypes.MaximumLevelReached;
        var pressed = await this._commands.PressAsync(Chat, "en", list.Buttons![0].Data!).ConfigureAwait(false);
        Assert.That(pressed.Buttons!.Select(b => b.Text), Is.EqualTo(new[] { "👤 Elf: off ❌", "👤 Hero: on ✅", "Turn on for all" }));
        Assert.That(await this.GetTypesAsync().ConfigureAwait(false), Is.EqualTo((PlayerTelegramCommands.AllTypes, without)));

        pressed = await this._commands.PressAsync(Chat, "en", pressed.Buttons![2].Data!).ConfigureAwait(false);
        Assert.That(await this.GetTypesAsync().ConfigureAwait(false), Is.EqualTo((PlayerTelegramCommands.AllTypes, PlayerTelegramCommands.AllTypes)));
        await this._commands.PressAsync(Chat, "en", pressed.Buttons![2].Data!).ConfigureAwait(false);
        Assert.That(await this.GetTypesAsync().ConfigureAwait(false), Is.EqualTo((without, without)));
    }

    /// <summary>
    /// Tests that only the chosen account is unlinked, after a question, and all of them only if that's chosen.
    /// </summary>
    [Test]
    public async Task OnlyChosenAccountIsUnlinkedAsync()
    {
        await this.LinkAsync(this._heroAccount, "Hero", "en").ConfigureAwait(false);
        await this.LinkAsync(this._elfAccount, "Elf", "en").ConfigureAwait(false);

        var stop = await this._commands.ExecuteAsync(Chat, "en", "/stop").ConfigureAwait(false);
        Assert.That(stop.Buttons!.Select(b => b.Text), Is.EqualTo(new[] { "👤 Elf", "👤 Hero", "All accounts" }));
        Assert.That(await this.GetTypesAsync().ConfigureAwait(false), Is.EqualTo((PlayerTelegramCommands.AllTypes, PlayerTelegramCommands.AllTypes)), "nothing is chosen yet");
        var unlinked = await this._commands.PressAsync(Chat, "en", stop.Buttons![0].Data!).ConfigureAwait(false);
        Assert.That(unlinked.Message!.Text, Does.Contain("account of Elf").And.EndWith("Still linked: Hero"));
        Assert.That(unlinked.Buttons, Is.Empty);
        Assert.That(await this.GetTypesAsync().ConfigureAwait(false), Is.EqualTo((PlayerTelegramCommands.AllTypes, default(AccountNotificationTypes?))));
        Assert.That((await this._commands.PressAsync(Chat, "en", stop.Buttons![0].Data!).ConfigureAwait(false)).Notice, Does.Contain("no longer valid"));

        // The button below the settings of an account asks first.
        var settings = await this._commands.ExecuteAsync(Chat, "en", "/status").ConfigureAwait(false);
        var question = (await this._commands.PressAsync(Chat, "en", settings.Buttons!.Last().Data!).ConfigureAwait(false)).Message!;
        Assert.That(question.Text, Does.Contain("Hero"));
        Assert.That((await this.GetTypesAsync().ConfigureAwait(false)).Hero, Is.Not.Null);
        await this._commands.PressAsync(Chat, "en", question.Buttons!.Single().Data!).ConfigureAwait(false);
        Assert.That((await this.GetTypesAsync().ConfigureAwait(false)).Hero, Is.Null);

        await this.LinkAsync(this._heroAccount, "Hero", "en").ConfigureAwait(false);
        await this.LinkAsync(this._elfAccount, "Elf", "en").ConfigureAwait(false);
        stop = await this._commands.ExecuteAsync(Chat, "en", "/stop").ConfigureAwait(false);
        Assert.That((await this._commands.PressAsync(Chat, "en", stop.Buttons!.Last().Data!).ConfigureAwait(false)).Message!.Text, Does.StartWith("You get no more messages."));
        Assert.That(await this.GetTypesAsync().ConfigureAwait(false), Is.EqualTo((default(AccountNotificationTypes?), default(AccountNotificationTypes?))));
    }

    /// <summary>
    /// Tests that neither another chat nor a changed or broken button can change an account, and that Telegram accepts the data of all buttons.
    /// </summary>
    [Test]
    public async Task ForeignAndBrokenButtonsDoNothingAsync()
    {
        await this.LinkAsync(this._heroAccount, "Hero", "en").ConfigureAwait(false);
        await this.LinkAsync(this._elfAccount, "Elf", "en", "77").ConfigureAwait(false);
        var link = (await this._links.GetLinkAsync(this._heroAccount, AccountLinkService.TelegramProvider).ConfigureAwait(false))!;
        var buttons = (await this._commands.ExecuteAsync(Chat, "en", "/status").ConfigureAwait(false)).Buttons!;
        Assert.That(buttons.Select(b => System.Text.Encoding.UTF8.GetByteCount(b.Data!)), Is.All.LessThanOrEqualTo(64), "Telegram allows no more");

        var own = buttons.Where(b => PlayerTelegramCommands.IsButton(b.Data!)).Select(b => ("77", b.Data!)).ToList();
        Assert.That(own, Has.Count.EqualTo(4), "the one for the hunting ground belongs to the others");
        string[] broken = ["a0", "a0:death", "a0::" + link.ExternalUserId, "a0:login:" + link.ExternalUserId, "a0:death:*", "ac::*", "aq::*", "un::", "un::Hero", "un::" + this._heroAccount, "l0:x:*", ":"];
        foreach (var (chat, data) in own.Concat(broken.Select(data => (Chat, data))).Append(("13", "un::*")).Append(("13", "l0:death:*")))
        {
            var result = await this._commands.PressAsync(chat, "en", data).ConfigureAwait(false);
            Assert.That(result.Notice, Does.Contain("no longer valid"), data);
            Assert.That(result.Message, Is.Null, data);
        }

        Assert.That(await this.GetTypesAsync().ConfigureAwait(false), Is.EqualTo((PlayerTelegramCommands.AllTypes, PlayerTelegramCommands.AllTypes)));
    }

    /// <summary>
    /// Tests that a chat with very many accounts still gets messages which Telegram accepts.
    /// </summary>
    [Test]
    public async Task ManyAccountsFitIntoMessagesAsync()
    {
        foreach (var language in PlayerTelegramTexts.Languages)
        {
            for (var i = 0; i < 90; i++)
            {
                var name = $"{language}Hunter{i:00}";
                var account = await this.CreateAccountAsync(name, name).ConfigureAwait(false);
                var code = await this._links.CreateCodeAsync(account, AccountLinkService.TelegramProvider, name).ConfigureAwait(false);
                await this._links.LinkAsync(AccountLinkService.TelegramProvider, code, $"{language}-{Guid.NewGuid():N}", language).ConfigureAwait(false);
            }

            foreach (var command in new[] { "/status", "/death", "/stop" })
            {
                var message = await this._commands.ExecuteAsync(language, language, command).ConfigureAwait(false);
                Assert.That(message.Text, Has.Length.LessThanOrEqualTo(4096), $"{command} {language}");
                Assert.That(message.Buttons, Has.Count.InRange(80, 100), $"{command} {language}");
            }
        }
    }

    /// <summary>
    /// Tests the bot with a copy of the Telegram API: it links a chat, answers, and sends a message about an event, also after Telegram asked to wait.
    /// </summary>
    [Test]
    public async Task BotTalksToTelegramAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var cancellationToken = timeout.Token;
        var sent = new ConcurrentQueue<(string Chat, string Text)>();
        var updates = new ConcurrentQueue<object>();
        var refusals = 1;
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var telegram = builder.Build();
        telegram.MapPost("/bot1:secret/{method}", async (string method, HttpRequest request) =>
        {
            var body = await JsonNode.ParseAsync(request.Body, cancellationToken: cancellationToken).ConfigureAwait(false);
            switch (method)
            {
                case "getMe":
                    return Results.Json(new { ok = true, result = new { username = "old_mu_bot" } });
                case "getUpdates":
                    if (!updates.TryDequeue(out var update))
                    {
                        await Task.Delay(50, cancellationToken).ConfigureAwait(false);
                        return Results.Json(new { ok = true, result = Array.Empty<object>() });
                    }

                    return Results.Json(new { ok = true, result = new[] { update } });
                case "sendMessage" when (string?)body!["chat_id"] == "13":
                    return Results.Json(new { ok = false, description = "Forbidden: bot was blocked by the user" }, statusCode: 403);
                case "sendMessage" when ((string?)body!["text"])!.StartsWith('☠') && Interlocked.Decrement(ref refusals) >= 0:
                    return Results.Json(new { ok = false, description = "Too Many Requests", parameters = new { retry_after = 1 } }, statusCode: 429);
                case "sendMessage":
                    sent.Enqueue(((string)body!["chat_id"]!, (string)body["text"]!));
                    return Results.Json(new { ok = true, result = new { } });
                default:
                    return Results.Json(new { ok = true, result = true });
            }
        });
        await telegram.StartAsync(cancellationToken).ConfigureAwait(false);
        this._settings.ApiUrl = telegram.Urls.Single();

        // The bot of a group must not answer there, and a player who blocked it doesn't stop it.
        updates.Enqueue(CreateUpdate(1, -5, "group", "/start"));
        updates.Enqueue(CreateUpdate(2, 13, "private", "/start"));
        updates.Enqueue(CreateUpdate(3, long.Parse(Chat), "private", "/start " + await this.CreateParameterAsync(this._heroAccount, "Hero", "ka").ConfigureAwait(false)));
        await this._bot.StartAsync(cancellationToken).ConfigureAwait(false);
        await WaitAsync(() => sent.Count == 1).ConfigureAwait(false);
        Assert.That(this._bot.UserName, Is.EqualTo("old_mu_bot"));
        Assert.That(sent.Single().Chat, Is.EqualTo(Chat));
        Assert.That(sent.Single().Text, Does.StartWith("✅ მზადაა"));

        await this._bot.OnGameEventAsync(new CharacterDiedEvent(0, DateTime.UtcNow, "Elf", null, "Dungeon", false)).ConfigureAwait(false);
        await this._bot.OnGameEventAsync(new CharacterDiedEvent(0, DateTime.UtcNow, "Hero", null, "Dungeon", false)).ConfigureAwait(false);
        await this._bot.OnGameEventAsync(new CharacterAfterRestartEvent(0, DateTime.UtcNow, "Hero", RestartOutcome.HuntingGoesOn)).ConfigureAwait(false);
        await WaitAsync(() => sent.Count == 3).ConfigureAwait(false);
        Assert.That(sent.Skip(1).Select(message => message.Text[..1]), Is.EqualTo(new[] { "☠", "✅" }));

        await this._bot.StopAsync(cancellationToken).ConfigureAwait(false);

        async Task WaitAsync(Func<bool> condition)
        {
            while (!condition())
            {
                await Task.Delay(20, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static object CreateUpdate(long id, long chatId, string type, string text)
        => new { update_id = id, message = new { chat = new { id = chatId, type }, from = new { language_code = "en" }, text } };

    private IPlayerContext CreateContext() => this._persistence.CreateNewPlayerContext(new GameConfiguration());

    private async Task<string> CreateParameterAsync(Guid accountId, string characterName, string language)
        => PlayerTelegramCommands.CreateStartParameter(await this._links.CreateCodeAsync(accountId, AccountLinkService.TelegramProvider, characterName).ConfigureAwait(false), language);

    private async Task<TelegramMessage> LinkAsync(Guid accountId, string characterName, string language, string chat = Chat)
        => await this._commands.ExecuteAsync(chat, null, "/start " + await this.CreateParameterAsync(accountId, characterName, language).ConfigureAwait(false)).ConfigureAwait(false);

    private async Task<(AccountNotificationTypes? Hero, AccountNotificationTypes? Elf)> GetTypesAsync()
        => ((await this._links.GetLinkAsync(this._heroAccount, AccountLinkService.TelegramProvider).ConfigureAwait(false))?.Notifications,
            (await this._links.GetLinkAsync(this._elfAccount, AccountLinkService.TelegramProvider).ConfigureAwait(false))?.Notifications);

    private async Task<Guid> CreateAccountAsync(string loginName, string characterName)
    {
        using var context = this.CreateContext();
        var account = context.CreateNew<Account>();
        account.LoginName = loginName;
        var character = context.CreateNew<Character>();
        character.Name = characterName;
        account.Characters.Add(character);
        await context.SaveChangesAsync().ConfigureAwait(false);
        return account.GetId();
    }
}
