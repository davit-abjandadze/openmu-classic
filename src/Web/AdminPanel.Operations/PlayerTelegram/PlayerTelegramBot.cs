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
/// The Telegram bot which tells players that their character died or reached the maximum level, and what became of it after a restart of the server.
/// The buttons below these messages send it back to its hunting ground, see <see cref="PlayerTelegramFarm"/>.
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
    private readonly AccountLinkService _links;
    private readonly PlayerTelegramCommands _commands;
    private readonly PlayerTelegramFarm _farm;
    private readonly PlayerTelegramSettings _settings;
    private readonly ILogger<PlayerTelegramBot> _logger;

    /// <summary>Initializes a new instance of the <see cref="PlayerTelegramBot"/> class.</summary>
    /// <param name="persistence">The persistence context provider.</param>
    /// <param name="servers">The servers.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="logger">The logger.</param>
    public PlayerTelegramBot(IPersistenceContextProvider persistence, IServerProvider servers, PlayerTelegramSettings settings, ILogger<PlayerTelegramBot> logger)
    {
        this._createContext = () => persistence.CreateNewPlayerContext(new GameConfiguration());
        this._links = new AccountLinkService(this._createContext);
        this._commands = new PlayerTelegramCommands(this._links, settings);
        this._farm = new PlayerTelegramFarm(this._links, this._createContext, servers, settings);
        this._settings = settings;
        this._logger = logger;
    }

    /// <summary>Gets the user name of the bot, without the <c>@</c>; <c>null</c>, as long as it isn't connected.</summary>
    public string? UserName { get; private set; }

    /// <inheritdoc />
    public ValueTask OnGameEventAsync(GameEvent gameEvent)
    {
        if (this._settings.IsConfigured && gameEvent is CharacterDiedEvent or CharacterAfterRestartEvent or CharacterReturnedToFarmEvent or OfflineSessionEndedEvent or CharacterReachedMaximumLevelEvent)
        {
            this._events.Writer.TryWrite(gameEvent);
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Gets the message about a game event.</summary>
    /// <param name="gameEvent">The game event.</param>
    /// <returns>The message; or <c>null</c>, if nobody wants to know it.</returns>
    internal async ValueTask<TelegramMessage?> GetMessageAsync(GameEvent gameEvent)
    {
        // Who pressed a button wants to know what became of it in any case.
        var (characterName, type) = gameEvent switch
        {
            CharacterDiedEvent died => (died.CharacterName, AccountNotificationTypes.CharacterDied),
            CharacterAfterRestartEvent afterRestart => (afterRestart.CharacterName, AccountNotificationTypes.ServerRestart),
            CharacterReturnedToFarmEvent returned => (returned.CharacterName, returned.IsAutomatic ? AccountNotificationTypes.CharacterDied : AccountNotificationTypes.None),
            OfflineSessionEndedEvent ended => (ended.CharacterName, AccountNotificationTypes.CharacterDied),
            CharacterReachedMaximumLevelEvent reached => (reached.CharacterName, AccountNotificationTypes.MaximumLevelReached),
            _ => (null, AccountNotificationTypes.None),
        };
        if (characterName is null)
        {
            return null;
        }

        AccountExternalLink? link;
        using (var context = this._createContext())
        {
            link = await context.GetAccountIdByCharacterNameAsync(characterName).ConfigureAwait(false) is { } accountId
                ? await context.GetAccountExternalLinkAsync(accountId, AccountLinkService.TelegramProvider).ConfigureAwait(false)
                : null;
        }

        if (link is not { ExternalUserId: not null, ExternalUserName: { } chatId } || !link.Notifications.HasFlag(type))
        {
            return null;
        }

        var language = PlayerTelegramCommands.GetLanguage(link);
        return gameEvent switch
        {
            CharacterDiedEvent died => await this.GetDeathMessageAsync(link, chatId, language, died).ConfigureAwait(false),
            CharacterAfterRestartEvent afterRestart => await this.GetRestartMessageAsync(link, chatId, language, afterRestart).ConfigureAwait(false),
            CharacterReturnedToFarmEvent returned => await this.GetReturnMessageAsync(link, chatId, language, returned).ConfigureAwait(false),
            OfflineSessionEndedEvent ended => new(chatId, PlayerTelegramTexts.Get(language, $"SessionEnded_{ended.Reason}", characterName)),
            CharacterReachedMaximumLevelEvent reached => new(
                chatId,
                PlayerTelegramTexts.Get(language, "MaximumLevelReached", characterName, reached.Level) + (reached.CanReset ? "\n" + PlayerTelegramTexts.Get(language, "CanReset") : string.Empty)),
            _ => null,
        };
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
        var offset = 0L;
        while (true)
        {
            try
            {
                if (this.UserName is null)
                {
                    await this.ConnectAsync(api, stoppingToken).ConfigureAwait(false);
                }

                var updates = await api.CallAsync("getUpdates", new { offset, timeout = TelegramApi.PollSeconds, allowed_updates = new[] { "message", "callback_query" } }, stoppingToken).ConfigureAwait(false);
                foreach (var update in updates as JsonArray ?? [])
                {
                    offset = Math.Max(offset, (long)update!["update_id"]! + 1);
                    await this.AnswerAsync(api, update["message"], stoppingToken).ConfigureAwait(false);
                    await this.AnswerButtonAsync(api, update["callback_query"], stoppingToken).ConfigureAwait(false);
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

    private async ValueTask AnswerAsync(TelegramApi api, JsonNode? message, CancellationToken cancellationToken)
    {
        if ((string?)message?["chat"]?["type"] != "private" || (long?)message["chat"]!["id"] is not { } chatId || (string?)message["text"] is not { Length: > 0 } text)
        {
            return;
        }

        try
        {
            var chat = chatId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var language = (string?)message["from"]?["language_code"];
            var answers = PlayerTelegramCommands.GetCommand(text) == PlayerTelegramFarm.Command
                ? await this._farm.GetStatusAsync(chat).ConfigureAwait(false)
                : [];
            if (answers.Count == 0)
            {
                answers = [await this._commands.ExecuteAsync(chat, language, text).ConfigureAwait(false)];
            }

            foreach (var answer in answers)
            {
                await this.SendAsync(api, answer, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // One message must not keep the others from being answered.
            this._logger.LogError(ex, "A message to the Telegram bot for players couldn't be answered.");
        }
    }

    private async ValueTask AnswerButtonAsync(TelegramApi api, JsonNode? query, CancellationToken cancellationToken)
    {
        if ((string?)query?["id"] is not { } queryId
            || (string?)query["data"] is not { } data
            || (string?)query["message"]?["chat"]?["type"] != "private"
            || (long?)query["message"]!["chat"]!["id"] is not { } chatId
            || (long?)query["message"]!["message_id"] is not { } messageId)
        {
            return;
        }

        try
        {
            var chat = chatId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var language = (string?)query["from"]?["language_code"];
            var result = PlayerTelegramCommands.IsButton(data)
                ? await this._commands.PressAsync(chat, language, data).ConfigureAwait(false)
                : await this._farm.PressAsync(chat, language, data).ConfigureAwait(false);
            await api.AnswerButtonAsync(queryId, result.Notice, result.IsAlert, cancellationToken).ConfigureAwait(false);
            if (result.Buttons is { } buttons)
            {
                await api.ReplaceButtonsAsync(chat, messageId, buttons, cancellationToken).ConfigureAwait(false);
            }

            if (result.Message is { } message)
            {
                await this.SendAsync(api, message, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // Telegram refuses an answer which comes too late, e.g. because the server was restarted, or buttons which stay the same.
            this._logger.LogWarning("A pressed button of the Telegram bot for players couldn't be answered: {Kind}, {Message}", ex.GetType().Name, ex.Message);
        }
    }

    private async ValueTask<TelegramMessage> GetDeathMessageAsync(AccountExternalLink link, string chatId, string language, CharacterDiedEvent died)
    {
        var text = PlayerTelegramTexts.Get(language, died.IsOffline ? "DiedOffline" : "Died", died.CharacterName, died.MapName, died.KillerName ?? "-");
        if (died.ReturnsInSeconds is { } seconds)
        {
            text += "\n\n" + PlayerTelegramTexts.Get(language, "ReturnsByItself", seconds);
        }

        return await this.AddButtonsAsync(link, died.CharacterName, chatId, language, text, died.IsOffline && died.ReturnsInSeconds is null ? "LogIn" : null).ConfigureAwait(false);
    }

    private async ValueTask<TelegramMessage> GetRestartMessageAsync(AccountExternalLink link, string chatId, string language, CharacterAfterRestartEvent afterRestart)
    {
        var text = PlayerTelegramTexts.Get(language, $"Restart_{afterRestart.Outcome}", afterRestart.CharacterName);
        return afterRestart.Outcome is RestartOutcome.NotReturned or RestartOutcome.ReturnedWithoutHunting
            ? await this.AddButtonsAsync(link, afterRestart.CharacterName, chatId, language, text, null).ConfigureAwait(false)
            : new(chatId, text);
    }

    private async ValueTask<TelegramMessage> GetReturnMessageAsync(AccountExternalLink link, string chatId, string language, CharacterReturnedToFarmEvent returned)
    {
        if (returned.Result != FarmReturnResult.Returned)
        {
            var reason = PlayerTelegramFarm.GetReason(language, returned.Result, returned.Value);
            var text = PlayerTelegramTexts.Get(language, "NotReturned", returned.CharacterName, returned.PlaceName, reason);
            return await this.AddButtonsAsync(link, returned.CharacterName, chatId, language, text, null).ConfigureAwait(false);
        }

        var info = await this._farm.GetInfoAsync(link.AccountId, returned.CharacterName).ConfigureAwait(false);
        return new(chatId, PlayerTelegramTexts.Get(language, "Returned", returned.CharacterName, returned.PlaceName) + (info is null ? string.Empty : await this._farm.GetOfferAsync(link, info).ConfigureAwait(false)));
    }

    /// <summary>Adds the buttons for the places of a character to a message.</summary>
    private async ValueTask<TelegramMessage> AddButtonsAsync(AccountExternalLink link, string characterName, string chatId, string language, string text, string? textWithoutButtons)
    {
        FarmReturnInfo? info = null;
        try
        {
            info = await this._farm.GetInfoAsync(link.AccountId, characterName).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // The message is more important than its buttons.
            this._logger.LogError(ex, "The hunting grounds of {Character} couldn't be loaded.", characterName);
        }

        if (info is null || this._farm.GetButtons(language, info) is not { Count: > 0 } buttons)
        {
            return new(chatId, textWithoutButtons is null ? text : text + "\n\n" + PlayerTelegramTexts.Get(language, textWithoutButtons));
        }

        return new(chatId, text + "\n\n" + PlayerTelegramTexts.Get(language, "ChoosePlace") + await this._farm.GetOfferAsync(link, info).ConfigureAwait(false), buttons);
    }

    private async Task SendEventsAsync(TelegramApi api, CancellationToken stoppingToken)
    {
        await foreach (var gameEvent in this._events.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                if (await this.GetMessageAsync(gameEvent).ConfigureAwait(false) is { } message)
                {
                    await this.SendAsync(api, message, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                this._logger.LogError(ex, "The Telegram message about {Event} couldn't be sent.", gameEvent.GetType().Name);
            }
        }
    }

    private async ValueTask SendAsync(TelegramApi api, TelegramMessage message, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            TimeSpan delay;
            try
            {
                await api.SendMessageAsync(message, cancellationToken).ConfigureAwait(false);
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
