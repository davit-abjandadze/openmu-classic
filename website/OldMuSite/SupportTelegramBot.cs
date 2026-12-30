namespace OldMu.Site;

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

/// <summary>
/// Lets the staff answer the messages of the visitors in Telegram: a reply to a message of the <see cref="TelegramNotifier"/>
/// goes into the chat on the site.
/// </summary>
/// <remarks>
/// It asks Telegram for new messages (long polling), so the site needs no address which Telegram can call. Only the chat of
/// the staff counts, everything else is ignored. No other program may read the messages of the same bot.
/// </remarks>
public sealed partial class SupportTelegramBot : BackgroundService
{
    /// <summary>The seconds for which Telegram waits for a new message, before it answers without one.</summary>
    private const int PollSeconds = 50;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(15);

    private readonly SupportStore _store;
    private readonly TelegramNotifier _telegram;
    private readonly IHttpClientFactory _clients;
    private readonly IOptionsMonitor<SiteOptions> _options;
    private readonly ILogger<SupportTelegramBot> _logger;

    /// <summary>Initializes a new instance of the <see cref="SupportTelegramBot"/> class.</summary>
    /// <param name="store">The chats.</param>
    /// <param name="telegram">Writes to the staff.</param>
    /// <param name="clients">Creates the http client.</param>
    /// <param name="options">The site options.</param>
    /// <param name="logger">The logger.</param>
    public SupportTelegramBot(SupportStore store, TelegramNotifier telegram, IHttpClientFactory clients, IOptionsMonitor<SiteOptions> options, ILogger<SupportTelegramBot> logger)
    {
        this._store = store;
        this._telegram = telegram;
        this._clients = clients;
        this._options = options;
        this._logger = logger;
    }

    /// <summary>The time after which a request to Telegram is given up.</summary>
    public static TimeSpan Timeout => TimeSpan.FromSeconds(PollSeconds + 20);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var offset = 0L;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!this._telegram.IsConfigured)
                {
                    await Task.Delay(RetryDelay, stoppingToken).ConfigureAwait(false);
                    continue;
                }

                var updates = await this.CallAsync("getUpdates", new { offset, timeout = PollSeconds, allowed_updates = new[] { "message" } }, stoppingToken).ConfigureAwait(false);
                foreach (var update in updates as JsonArray ?? [])
                {
                    offset = Math.Max(offset, (long)update!["update_id"]! + 1);
                    if (update["message"] is { } message)
                    {
                        await this.AnswerAsync(message, stoppingToken).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // The text of other exceptions could contain the address with the token, so only their kind is logged.
                this._logger.LogWarning("The answers of the staff in Telegram couldn't be read: {Reason}", ex is TelegramException ? ex.Message : ex.GetType().Name);
                await Task.Delay(RetryDelay, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private async Task AnswerAsync(JsonNode message, CancellationToken cancellationToken)
    {
        // Visitors can write what they want into their messages, but the first line comes from the site.
        var chatId = ((long?)message["chat"]?["id"])?.ToString(CultureInfo.InvariantCulture);
        if (chatId != this._options.CurrentValue.TelegramChatId.Trim()
            || CodeOfMessage().Match((string?)message["reply_to_message"]?["text"] ?? string.Empty) is not { Success: true } match)
        {
            return;
        }

        var code = match.Groups[1].Value;
        var messageId = (long)message["message_id"]!;
        if ((string?)message["text"] is not { Length: > 0 } text)
        {
            this._telegram.Send($"⚠️ {code}: საიტზე მხოლოდ ტექსტი იგზავნება, ეს პასუხი არ გაიგზავნა.");
        }
        else if (!this._store.AddAnswer(code, text, messageId))
        {
            this._telegram.Send($"⚠️ {code}: ეს მიმოწერა აღარ არსებობს, პასუხი არ გაიგზავნა.");
        }
        else
        {
            this._logger.LogInformation("Support chat {Code}: answered in Telegram.", code);
            await this.CallAsync("setMessageReaction", new { chat_id = chatId, message_id = messageId, reaction = new[] { new { type = "emoji", emoji = "👍" } } }, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<JsonNode?> CallAsync(string method, object arguments, CancellationToken cancellationToken)
    {
        using var client = this._clients.CreateClient(nameof(SupportTelegramBot));
        using var body = new StringContent(JsonSerializer.Serialize(arguments), Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(TelegramNotifier.GetAddress(this._options.CurrentValue, method), body, cancellationToken).ConfigureAwait(false);
        var answer = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        return response.IsSuccessStatusCode ? answer?["result"] : throw new TelegramException($"{(int)response.StatusCode} {(string?)answer?["description"]}");
    }

    [GeneratedRegex("^💬 (S-[2-9A-Z]{5}) ")]
    private static partial Regex CodeOfMessage();

    private sealed class TelegramException(string message) : Exception(message);
}
