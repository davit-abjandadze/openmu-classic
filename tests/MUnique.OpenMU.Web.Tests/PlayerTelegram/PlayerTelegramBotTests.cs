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

        Assert.That(answer, Does.Contain("Hero"));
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

        Assert.That(await this._commands.ExecuteAsync(Chat, "ru", "/start " + code.ToLowerInvariant()).ConfigureAwait(false), Does.StartWith("✅ Готово"));
        Assert.That(await this._commands.ExecuteAsync("77", "ka", "/start " + code).ConfigureAwait(false), Does.Contain("https://mu.example.com/ka/account"));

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
    /// Tests that a player with two accounts gets the messages of both in one chat, and turns them on and off for both.
    /// </summary>
    [Test]
    public async Task ChatWithTwoAccountsAsync()
    {
        await this.LinkAsync(this._heroAccount, "Hero", "en").ConfigureAwait(false);
        await this.LinkAsync(this._elfAccount, "Elf", "en").ConfigureAwait(false);
        await this._links.SetNotificationAsync(this._elfAccount, AccountLinkService.TelegramProvider, AccountNotificationTypes.CharacterDied, false).ConfigureAwait(false);
        Assert.That(await this.GetTypesAsync().ConfigureAwait(false), Is.EqualTo((PlayerTelegramCommands.AllTypes, AccountNotificationTypes.ServerRestart)));

        // One of them is off, so the first command turns it on for both.
        Assert.That(await this._commands.ExecuteAsync(Chat, "en", "/death").ConfigureAwait(false), Does.Contain("Elf").And.Contain("Hero").And.Not.Contain("❌"));
        Assert.That(await this.GetTypesAsync().ConfigureAwait(false), Is.EqualTo((PlayerTelegramCommands.AllTypes, PlayerTelegramCommands.AllTypes)));
        await this._commands.ExecuteAsync(Chat, "en", "/restart").ConfigureAwait(false);
        Assert.That(await this.GetTypesAsync().ConfigureAwait(false), Is.EqualTo((AccountNotificationTypes.CharacterDied, AccountNotificationTypes.CharacterDied)));

        await this._commands.ExecuteAsync("77", "en", "/stop").ConfigureAwait(false);
        Assert.That(await this.GetTypesAsync().ConfigureAwait(false), Is.EqualTo((AccountNotificationTypes.CharacterDied, AccountNotificationTypes.CharacterDied)), "a foreign chat changes nothing");
        await this._commands.ExecuteAsync(Chat, "en", "/stop").ConfigureAwait(false);
        Assert.That(await this.GetTypesAsync().ConfigureAwait(false), Is.EqualTo((default(AccountNotificationTypes?), default(AccountNotificationTypes?))));
        Assert.That(await this._commands.ExecuteAsync(Chat, "ka-GE", "/status").ConfigureAwait(false), Does.StartWith("გამარჯობა"));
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

    private async Task LinkAsync(Guid accountId, string characterName, string language, string chat = Chat)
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
