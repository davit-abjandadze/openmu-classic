// <copyright file="PlayerTelegramBot.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;

using System.Net;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.AccountLinking;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;

/// <summary>
/// The Telegram bot which tells players that their character died, and what became of it after a restart of the server.
/// </summary>
/// <remarks>
/// It asks Telegram for new messages, so it needs no public address. Nothing of the game ever waits for Telegram:
/// the events are queued and handled one after the other in the background.
/// </remarks>
public sealed class PlayerTelegramBot : BackgroundService, IGameEventListener
{
    private const int MaximumQueuedEvents = 1000;

    private const int Attempts = 3;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(15);

    private static readonly TimeSpan WrongTokenDelay = TimeSpan.FromMinutes(10);

    private readonly Channel<GameEvent> _events = Channel.CreateBounded<GameEvent>(new BoundedChannelOptions(MaximumQueuedEvents) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
    private readonly Func<IPlayerContext> _createContext;
    private readonly PlayerTelegramSettings _settings;
    private readonly ILogger<PlayerTelegramBot> _logger;

    /// <summary>Initializes a new instance of the <see cref="PlayerTelegramBot"/> class.</summary>
    /// <param name="persistence">The persistence context provider.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="logger">The logger.</param>
    public PlayerTelegramBot(IPersistenceContextProvider persistence, PlayerTelegramSettings settings, ILogger<PlayerTelegramBot> logger)
    {
        this._createContext = () => persistence.CreateNewPlayerContext(new GameConfiguration());
        this._settings = settings;
        this._logger = logger;
    }

    /// <summary>Gets the user name of the bot, without the <c>@</c>; <c>null</c>, as long as it isn't connected.</summary>
    public string? UserName { get; private set; }

    /// <inheritdoc />
    public ValueTask OnGameEventAsync(GameEvent gameEvent)
    {
        if (this._settings.IsConfigured && gameEvent is CharacterDiedEvent or CharacterAfterRestartEvent)
        {
            this._events.Writer.TryWrite(gameEvent);
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Gets the message about a game event.</summary>
    /// <param name="gameEvent">The game event.</param>
    /// <returns>The identifier of the chat and the text; or <c>null</c>, if nobody wants to know it.</returns>
    internal async ValueTask<(string ChatId, string Text)?> GetMessageAsync(GameEvent gameEvent)
    {
        var (characterName, type) = gameEvent switch
        {
            CharacterDiedEvent died => (died.CharacterName, AccountNotificationTypes.CharacterDied),
            CharacterAfterRestartEvent afterRestart => (afterRestart.CharacterName, AccountNotificationTypes.ServerRestart),
            _ => (null, AccountNotificationTypes.None),
        };
        if (characterName is null)
        {
            return null;
        }

        using var context = this._createContext();
        if (await context.GetAccountIdByCharacterNameAsync(characterName).ConfigureAwait(false) is not { } accountId
            || await context.GetAccountExternalLinkAsync(accountId, AccountLinkService.TelegramProvider).ConfigureAwait(false) is not { ExternalUserId: not null, ExternalUserName: { } chatId } link
            || !link.Notifications.HasFlag(type))
        {
            return null;
        }

        var language = PlayerTelegramCommands.GetLanguage(link);
        return (chatId, gameEvent switch
        {
            CharacterDiedEvent died => PlayerTelegramTexts.Get(language, died.IsOffline ? "DiedOffline" : "Died", characterName, died.MapName, died.KillerName ?? "-"),
            CharacterAfterRestartEvent { Outcome: var outcome } => PlayerTelegramTexts.Get(language, $"Restart_{outcome}", characterName),
            _ => string.Empty,
        });
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!this._settings.IsConfigured)
        {
            return;
        }

        using var api = new TelegramApi(this._settings);
        try
        {
            await Task.WhenAll(this.ReceiveAsync(api, stoppingToken), this.SendEventsAsync(api, stoppingToken)).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server stops.
        }
    }

    private async Task ReceiveAsync(TelegramApi api, CancellationToken stoppingToken)
    {
        var commands = new PlayerTelegramCommands(new AccountLinkService(this._createContext), this._settings);
        var offset = 0L;
        while (true)
        {
            try
            {
                if (this.UserName is null)
                {
                    await this.ConnectAsync(api, stoppingToken).ConfigureAwait(false);
                }

                var updates = await api.CallAsync("getUpdates", new { offset, timeout = TelegramApi.PollSeconds, allowed_updates = new[] { "message" } }, stoppingToken).ConfigureAwait(false);
                foreach (var update in updates as JsonArray ?? [])
                {
                    offset = Math.Max(offset, (long)update!["update_id"]! + 1);
                    await this.AnswerAsync(api, commands, update["message"], stoppingToken).ConfigureAwait(false);
                }
            }
            catch (TelegramApiException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound)
            {
                this._logger.LogError("Telegram doesn't know the token of the bot for players. Check the {Section} settings.", PlayerTelegramSettings.SectionName);
                await Task.Delay(WrongTokenDelay, stoppingToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // E.g. a conflict, when another program uses the same bot.
                this._logger.LogWarning("The Telegram bot for players couldn't get new messages: {Kind}, {Message}", ex.GetType().Name, ex.Message);
                await Task.Delay((ex as TelegramApiException)?.RetryAfter ?? RetryDelay, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    private async ValueTask ConnectAsync(TelegramApi api, CancellationToken cancellationToken)
    {
        var bot = await api.CallAsync("getMe", new { }, cancellationToken).ConfigureAwait(false);
        foreach (var language in PlayerTelegramTexts.Languages)
        {
            var commands = PlayerTelegramCommands.Commands.Select(command => new { command, description = PlayerTelegramTexts.Get(language, "Command_" + command) });

            // Without a language, the commands are shown to everyone else.
            await api.CallAsync("setMyCommands", new { commands, language_code = language == PlayerTelegramTexts.Languages[0] ? string.Empty : language }, cancellationToken).ConfigureAwait(false);
        }

        this.UserName = (string?)bot?["username"];
        this._logger.LogInformation("The Telegram bot for players is connected: {UserName}", this.UserName);
    }

    private async ValueTask AnswerAsync(TelegramApi api, PlayerTelegramCommands commands, JsonNode? message, CancellationToken cancellationToken)
    {
        if ((string?)message?["chat"]?["type"] != "private" || (long?)message["chat"]!["id"] is not { } chatId || (string?)message["text"] is not { Length: > 0 } text)
        {
            return;
        }

        try
        {
            var chat = chatId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var answer = await commands.ExecuteAsync(chat, (string?)message["from"]?["language_code"], text).ConfigureAwait(false);
            await this.SendAsync(api, chat, answer, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // One message must not keep the others from being answered.
            this._logger.LogError(ex, "A message to the Telegram bot for players couldn't be answered.");
        }
    }

    private async Task SendEventsAsync(TelegramApi api, CancellationToken stoppingToken)
    {
        await foreach (var gameEvent in this._events.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                if (await this.GetMessageAsync(gameEvent).ConfigureAwait(false) is { } message)
                {
                    await this.SendAsync(api, message.ChatId, message.Text, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                this._logger.LogError(ex, "The Telegram message about {Event} couldn't be sent.", gameEvent.GetType().Name);
            }
        }
    }

    private async ValueTask SendAsync(TelegramApi api, string chatId, string text, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            TimeSpan delay;
            try
            {
                await api.SendMessageAsync(chatId, text, cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (TelegramApiException ex) when (ex.StatusCode == HttpStatusCode.Forbidden)
            {
                // The player blocked the bot. The link stays, so that it works again after the player unblocked it.
                this._logger.LogInformation("A player doesn't accept messages of the Telegram bot anymore.");
                return;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested && attempt < Attempts && ex is not TelegramApiException { StatusCode: HttpStatusCode.BadRequest })
            {
                delay = (ex as TelegramApiException)?.RetryAfter ?? RetryDelay;
            }

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }
    }
}
