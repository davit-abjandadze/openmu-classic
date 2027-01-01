namespace OldMu.Site;

using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Options;

/// <summary>
/// Tells the admin in Telegram what happens with the donations: a new order, a payment which the
/// CryptoBot or NOWPayments confirmed, a reward which was given, and a problem which needs a look.
/// It also passes on what visitors write in the support messenger.
/// </summary>
/// <remarks>
/// The messages are sent by a bot (<c>Site__TelegramBotToken</c>, from @BotFather) to one chat
/// (<c>Site__TelegramChatId</c>); without both, nothing is sent. They are queued and sent one after
/// the other in the background, so that a slow or unreachable Telegram never holds up an order.
/// A message which can't be sent is only logged.
/// </remarks>
public sealed class TelegramNotifier : BackgroundService
{
    /// <summary>Messages which wait at most; more are dropped, e.g. while Telegram is down for long.</summary>
    private const int MaximumQueuedMessages = 200;

    /// <summary>The longest text which Telegram allows below a photo or video.</summary>
    private const int MaximumCaptionLength = 1024;

    private readonly Channel<QueuedMessage> _queue = Channel.CreateBounded<QueuedMessage>(new BoundedChannelOptions(MaximumQueuedMessages) { FullMode = BoundedChannelFullMode.DropOldest });
    private readonly IHttpClientFactory _clients;
    private readonly IOptionsMonitor<SiteOptions> _options;
    private readonly SupportFiles _files;
    private readonly DownloadThrottle _throttle;
    private readonly ILogger<TelegramNotifier> _logger;

    /// <summary>Initializes a new instance of the <see cref="TelegramNotifier"/> class.</summary>
    /// <param name="clients">Creates the http client.</param>
    /// <param name="options">The site options.</param>
    /// <param name="files">The photos and videos of the support chats.</param>
    /// <param name="throttle">Limits how fast they go out.</param>
    /// <param name="logger">The logger.</param>
    public TelegramNotifier(IHttpClientFactory clients, IOptionsMonitor<SiteOptions> options, SupportFiles files, DownloadThrottle throttle, ILogger<TelegramNotifier> logger)
    {
        this._files = files;
        this._throttle = throttle;
        this._clients = clients;
        this._options = options;
        this._logger = logger;
    }

    /// <summary>Gets a value indicating whether a bot and a chat are set.</summary>
    public bool IsConfigured
        => !string.IsNullOrWhiteSpace(this._options.CurrentValue.TelegramBotToken) && !string.IsNullOrWhiteSpace(this._options.CurrentValue.TelegramChatId);

    /// <summary>Reports a new order.</summary>
    /// <param name="order">The order.</param>
    public void OrderCreated(DonationOrder order)
        => this.Send(order.Method is PaymentMethod.CryptoBot or PaymentMethod.NowPayments
            ? $"🆕 ახალი შეკვეთა (კრიპტო, გადახდას ელოდება)\n{Describe(order)}"
            : order.Method is PaymentMethod.PayPal
                ? $"🆕 ახალი შეკვეთა — შეამოწმე PayPal!\n{Describe(order)}\nშენიშვნაში (note) უნდა ეწეროს: {order.Code}\n{this.AdminLink()}"
                : order.Method is PaymentMethod.LavaTop
                ? $"🆕 ახალი შეკვეთა — შეამოწმე lava.top!\n{Describe(order)}\nკომენტარში უნდა ეწეროს: {order.Code}\n{this.AdminLink()}"
                : $"🆕 ახალი შეკვეთა — შეამოწმე ბანკი!\n{Describe(order)}\nდანიშნულებაში უნდა ეწეროს: {order.Code}\n{this.AdminLink()}");

    /// <summary>Reports a payment which the CryptoBot or NOWPayments confirmed.</summary>
    /// <param name="order">The order.</param>
    public void OrderPaid(DonationOrder order)
        => this.Send($"💰 გადახდილია ({MethodName(order.Method)}){(order.Coins > 0 ? ", Mu Coin ბალანსზეა" : null)}\n{Describe(order)}");

    /// <summary>Reports a crypto payment which needs a look: paid only in part, failed or refunded.</summary>
    /// <param name="order">The order, with the problem as its last error.</param>
    public void PaymentProblem(DonationOrder order)
        => this.Send($"⚠️ შესამოწმებელი გადახდა\n{Describe(order)}\n{order.LastError}\n{this.AdminLink()}");

    /// <summary>
    /// Reports a reward which was given. When a player spends Mu Coins, nothing is reported: they were reported when they were bought,
    /// and a second message would look like another payment.
    /// </summary>
    /// <param name="order">The order, as it was before the reward.</param>
    /// <param name="result">The result of the reward.</param>
    public void OrderDelivered(DonationOrder order, RewardResult result)
    {
        if (order.Method == PaymentMethod.MuCoin)
        {
            return;
        }

        var detail = order.NewName is not null
            ? $"ახალი სახელი: {order.NewName}"
            : order.NewClass is not null
            ? $"ახალი კლასი: {result.CharacterClass}"
            : order.Backpacks > 0
            ? $"ინვენტარის გაფართოება: {result.InventoryExtensions}/4"
            : order.VaultExpansion
            ? "საწყობს მეორე გვერდი აქვს"
            : order.FarmReturn
            ? "ფარმზე დაბრუნება გახსნილია"
            : string.Join(" · ", new[]
            {
                order.VipDays > 0 ? DescribeStatus("VIP", result.VipUntil) : null,
                order.LegendDays > 0 ? DescribeStatus("Legend", result.LegendUntil) : null,
                order.PveDays > 0 ? DescribeStatus("PvE ბუფი", result.PveUntil) : null,
            }.OfType<string>());
        this.Send($"✅ ჩაირიცხა\n{Describe(order)}\nანგარიში: {result.LoginName} · {detail}");
    }

    /// <summary>
    /// Reports an order whose reward failed or may not have been given. Refused Mu Coins go back to the player by themselves, so only
    /// the ones which somebody has to check are reported, and not like a payment.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="result">The result of the reward.</param>
    public void OrderProblem(DonationOrder order, RewardResult result)
    {
        if (order.Method != PaymentMethod.MuCoin)
        {
            this.Send($"⚠️ {(result.Status == RewardStatus.Uncertain ? "შესამოწმებელია" : "ვერ ჩაირიცხა")}\n{Describe(order)}\n{result.Error}\n{this.AdminLink()}");
        }
        else if (result.Status == RewardStatus.Uncertain)
        {
            this.Send($"🛠 სერვისი შესამოწმებელია (ეს გადახდა არ არის)\n{Describe(order)}\n{result.Error}\n{this.AdminLink()}");
        }
        else
        {
            // The player got the Mu Coins back and can choose again.
        }
    }

    /// <summary>Passes on a message of a visitor. The <see cref="SupportTelegramBot"/> finds the chat of a reply by the first line.</summary>
    /// <param name="chat">The chat with the message.</param>
    /// <param name="text">The text; can be empty with a file.</param>
    /// <param name="file">The photo or video, if any.</param>
    /// <param name="page">The page on which it was written.</param>
    public void SupportMessage(SupportChat chat, string text, SupportFile? file, string? page)
        => this.Queue(new(string.Join('\n', new[]
        {
            $"💬 {chat.Code} · {(chat.LoginName is null ? "ანგარიშში არ არის შესული" : $"ანგარიში {chat.LoginName}")}",
            chat.Name is null ? null : $"სახელი (თვითონ ჩაწერა): {chat.Name}",
            $"ენა {chat.Language} · {page}",
            null,
            text.Length > 0 ? text : file is { IsVideo: true } ? "🎬 ვიდეო" : "📷 ფოტო",
            null,
            $"↩️ უპასუხე ამ შეტყობინებას (Reply) ან აქ: {this.AdminLink()}",
        }.Where((line, index) => line is not null || index is 3 or 5)), file, chat.Code));

    /// <summary>Gets the address of a method of the Telegram Bot API.</summary>
    /// <param name="options">The site options with the token.</param>
    /// <param name="method">The name of the method.</param>
    /// <returns>The address; it contains the token, so it must not get into a log.</returns>
    internal static Uri GetAddress(SiteOptions options, string method) => new($"{options.TelegramApiUrl.TrimEnd('/')}/bot{options.TelegramBotToken.Trim()}/{method}");

    /// <summary>Gets the address of a file which somebody sent to the bot.</summary>
    /// <param name="options">The site options with the token.</param>
    /// <param name="path">The path of the file, as Telegram tells it.</param>
    /// <returns>The address; it contains the token, so it must not get into a log.</returns>
    internal static Uri GetFileAddress(SiteOptions options, string path) => new($"{options.TelegramApiUrl.TrimEnd('/')}/file/bot{options.TelegramBotToken.Trim()}/{path}");

    /// <summary>Queues a message, if a bot and a chat are set.</summary>
    /// <param name="text">The text.</param>
    public void Send(string text) => this.Queue(new(text));

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var message in this._queue.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
            {
                if (message.File is { } file)
                {
                    await this.SendFileNowAsync(message.Text, file, message.ChatCode!, stoppingToken).ConfigureAwait(false);
                }
                else
                {
                    await this.SendNowAsync(message.Text, stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The site stops.
        }
    }

    private static string DescribeStatus(string name, DateTime? until)
        => until is { } end ? $"{name} {end.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC-მდე" : name;

    private static string Describe(DonationOrder order)
    {
        if (order.Coins != 0)
        {
            return $"{order.Code} · ანგარიში {order.LoginName} · {order.Coins} Mu Coin\n{order.Amount.ToString("0.##", CultureInfo.InvariantCulture)} {order.Currency} ({MethodName(order.Method)})";
        }

        var reward = order.NewName is not null
            ? $"სახელის შეცვლა → {order.NewName}"
            : order.NewClass is not null
            ? $"კლასის ცვლილება → {order.NewClass}"
            : order.Backpacks > 0
            ? (order.Backpacks == 1 ? "Magic Backpack" : $"Magic Backpack ×{order.Backpacks}")
            : order.VaultExpansion
            ? "საწყობის გაფართოება"
            : order.FarmReturn
            ? "ფარმზე დაბრუნება"
            : string.Join(" + ", new[]
            {
                order.VipDays > 0 ? $"VIP {order.VipDays} დღე" : null,
                order.LegendDays > 0 ? $"Legend {order.LegendDays} დღე" : null,
                order.PveDays > 0 ? $"PvE ბუფი {order.PveDays} დღე" : null,
            }.OfType<string>());
        return $"{order.Code} · {order.Character} · {reward}\n" + (order.Method == PaymentMethod.MuCoin
            ? $"{order.Amount.ToString("0", CultureInfo.InvariantCulture)} Mu Coin"
            : $"{order.Amount.ToString("0.##", CultureInfo.InvariantCulture)} {order.Currency} ({MethodName(order.Method)})");
    }

    private static string MethodName(PaymentMethod method) => method switch
    {
        PaymentMethod.Bog => "BOG",
        PaymentMethod.NowPayments => "NOWPayments",
        PaymentMethod.PayPal => "PayPal",
        PaymentMethod.LavaTop => "lava.top",
        _ => "CryptoBot",
    };

    private string AdminLink()
    {
        var publicUrl = this._options.CurrentValue.PublicUrl.TrimEnd('/');
        return publicUrl.Length > 0 ? $"{publicUrl}/admin" : "/admin";
    }

    private void Queue(QueuedMessage message)
    {
        if (this.IsConfigured)
        {
            this._queue.Writer.TryWrite(message);
        }
    }

    private async Task SendNowAsync(string text, CancellationToken cancellationToken)
    {
        using var content = new StringContent(
            JsonSerializer.Serialize(new { chat_id = this._options.CurrentValue.TelegramChatId.Trim(), text, disable_web_page_preview = true }),
            System.Text.Encoding.UTF8,
            "application/json");
        await this.PostAsync(nameof(TelegramNotifier), "sendMessage", content, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sends a photo or video with the text below it, or only the text if Telegram doesn't take the file.</summary>
    private async Task SendFileNowAsync(string text, SupportFile file, string chatCode, CancellationToken cancellationToken)
    {
        var caption = text;
        if (text.Length > MaximumCaptionLength)
        {
            // The first line has to be the same, so that an answer to the file finds the chat, too.
            await this.SendNowAsync(text, cancellationToken).ConfigureAwait(false);
            caption = $"💬 {chatCode} · {(file.IsVideo ? "🎬 ვიდეო" : "📷 ფოტო")}";
        }

        // As a photo or video it's shown in the chat. Telegram refuses some of them (e.g. very long screenshots), but takes them as a document.
        var isSent = (file.IsVideo
            ? file.Type != "webm" && await TrySendAsync("sendVideo", "video").ConfigureAwait(false)
            : await TrySendAsync("sendPhoto", "photo").ConfigureAwait(false))
            || await TrySendAsync("sendDocument", "document").ConfigureAwait(false);
        if (!isSent)
        {
            await this.SendNowAsync($"{caption}\n\n⚠️ ფაილი Telegram-ში ვერ გაიგზავნა, ნახე ადმინის გვერდზე.", cancellationToken).ConfigureAwait(false);
        }

        async Task<bool> TrySendAsync(string method, string field)
        {
            var path = this._files.GetPath(file);
            if (!File.Exists(path))
            {
                return false;
            }

            using var content = new MultipartFormDataContent
            {
                { new StringContent(this._options.CurrentValue.TelegramChatId.Trim()), "chat_id" },
                { new StringContent(caption), "caption" },
                { new ThrottledFileContent(path, this._throttle), field, $"{chatCode}.{file.Type}" },
            };
            return await this.PostAsync(nameof(SupportFiles), method, content, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<bool> PostAsync(string clientName, string method, HttpContent content, CancellationToken cancellationToken)
    {
        try
        {
            using var client = this._clients.CreateClient(clientName);
            using var response = await client.PostAsync(GetAddress(this._options.CurrentValue, method), content, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                // The answer names the problem (e.g. "chat not found"), never the token.
                var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                this._logger.LogWarning("Telegram {Method} failed with {Status}: {Body}", method, (int)response.StatusCode, body.Length > 300 ? body[..300] : body);
            }

            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // The exception text could contain the address with the token, so only its kind is logged.
            this._logger.LogWarning("Telegram {Method} failed: {Kind}.", method, ex.GetType().Name);
            return false;
        }
    }

    private sealed record QueuedMessage(string Text, SupportFile? File = null, string? ChatCode = null);
}
