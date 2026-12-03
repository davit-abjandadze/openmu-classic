namespace OldMu.Site;

using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

/// <summary>An invoice of NOWPayments: a payment page on which the donor chooses the crypto currency.</summary>
/// <param name="InvoiceId">The id of the invoice.</param>
/// <param name="InvoiceUrl">The link to the payment page.</param>
public sealed record NowPaymentsInvoice(long InvoiceId, string InvoiceUrl);

/// <summary>
/// A payment of NOWPayments, as the IPN callback and <c>GET payment/{id}</c> describe it. An invoice gets one
/// payment for each crypto currency which the donor chooses on its page.
/// </summary>
/// <param name="PaymentId">The id of the payment.</param>
/// <param name="InvoiceId">The id of the invoice from which the payment was created.</param>
/// <param name="Status">
/// The state: <c>waiting</c>, <c>confirming</c>, <c>confirmed</c>, <c>sending</c>, <c>partially_paid</c>,
/// <c>finished</c> (the money arrived), <c>failed</c>, <c>refunded</c> or <c>expired</c>.
/// </param>
/// <param name="OrderId">The order id which was sent with the invoice: the code of our order.</param>
/// <param name="PayAmount">The amount which the donor has to send, in <paramref name="PayCurrency"/>.</param>
/// <param name="ActuallyPaid">The amount which the donor sent, in <paramref name="PayCurrency"/>.</param>
/// <param name="PayCurrency">The crypto currency, e.g. <c>usdcsol</c>.</param>
/// <param name="ParentPaymentId">For a repeated deposit to the address of a payment, the id of that payment.</param>
public sealed record NowPaymentsPayment(long PaymentId, long? InvoiceId, string Status, string? OrderId, decimal? PayAmount, decimal? ActuallyPaid, string? PayCurrency, long? ParentPaymentId);

/// <summary>
/// Talks to the API of NOWPayments (<c>POST invoice</c>, <c>GET payment/{id}</c>) and checks its IPN callbacks.
/// </summary>
/// <remarks>
/// Unlike the CryptoBot, NOWPayments needs no Telegram: the donor pays from any wallet or exchange to an
/// address on the invoice page. Which crypto currencies the page offers is set in the NOWPayments dashboard.
/// The API key and the IPN secret come from that dashboard (<c>Site__NowPaymentsApiKey</c>,
/// <c>Site__NowPaymentsIpnSecret</c>). NOWPayments reports the state of a payment by calling the site
/// (<c>/api/donate/nowpayments</c>), so the site needs its public address (<c>Site__PublicUrl</c>).
/// Payments can only be asked for by their id, which only the callback names, so <see cref="DonationWorker"/>
/// asks again for payments it heard of, in case a later callback got lost.
/// </remarks>
public sealed class NowPaymentsClient
{
    /// <summary>The path of the IPN callback of the site.</summary>
    public const string CallbackPath = "/api/donate/nowpayments";

    /// <summary>
    /// How long a payment can be paid: NOWPayments lets a payment expire after seven days. An order whose
    /// payment didn't finish by then (and a day more) expires.
    /// </summary>
    public static readonly TimeSpan PaymentLifetime = TimeSpan.FromDays(8);

    private readonly HttpClient _client;
    private readonly IOptionsMonitor<SiteOptions> _options;
    private readonly ILogger<NowPaymentsClient> _logger;

    /// <summary>Initializes a new instance of the <see cref="NowPaymentsClient"/> class.</summary>
    /// <param name="client">The http client.</param>
    /// <param name="options">The site options.</param>
    /// <param name="logger">The logger.</param>
    public NowPaymentsClient(HttpClient client, IOptionsMonitor<SiteOptions> options, ILogger<NowPaymentsClient> logger)
    {
        this._client = client;
        this._options = options;
        this._logger = logger;
    }

    /// <summary>Gets a value indicating whether the API key, the IPN secret and the public address of the site are set.</summary>
    public bool IsConfigured => this.GetMissingSettings().Count == 0;

    /// <summary>Gets the settings which are missing for NOWPayments, for the admin page.</summary>
    /// <returns>The names of the missing environment settings.</returns>
    public List<string> GetMissingSettings()
    {
        var options = this._options.CurrentValue;
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(options.NowPaymentsApiKey))
        {
            missing.Add("Site__NowPaymentsApiKey");
        }

        if (string.IsNullOrWhiteSpace(options.NowPaymentsIpnSecret))
        {
            missing.Add("Site__NowPaymentsIpnSecret");
        }

        if (string.IsNullOrWhiteSpace(options.PublicUrl))
        {
            missing.Add("Site__PublicUrl");
        }

        return missing;
    }

    /// <summary>Creates an invoice in USD, which the donor pays in a crypto currency of their choice.</summary>
    /// <param name="amountUsd">The amount.</param>
    /// <param name="orderCode">The code of our order; NOWPayments shows it as order id.</param>
    /// <param name="description">The text which the donor sees on the invoice page.</param>
    /// <param name="returnUrl">The page to which the donor gets back after the payment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The invoice; <c>null</c> if it couldn't be created.</returns>
    public async Task<NowPaymentsInvoice?> CreateInvoiceAsync(decimal amountUsd, string orderCode, string description, string returnUrl, CancellationToken cancellationToken)
    {
        if (!this.IsConfigured)
        {
            return null;
        }

        var parameters = new JsonObject
        {
            ["price_amount"] = amountUsd,
            ["price_currency"] = "usd",
            ["order_id"] = orderCode,
            ["order_description"] = description,
            ["ipn_callback_url"] = this._options.CurrentValue.PublicUrl.TrimEnd('/') + CallbackPath,
            ["success_url"] = returnUrl,
            ["cancel_url"] = returnUrl,
            ["partially_paid_url"] = returnUrl,
        };

        var result = await this.CallAsync(HttpMethod.Post, "invoice", parameters, cancellationToken).ConfigureAwait(false);
        if (result is not JsonObject invoice || ReadLong(invoice["id"]) is not { } id || (string?)invoice["invoice_url"] is not { Length: > 0 } url)
        {
            return null;
        }

        return new(id, url);
    }

    /// <summary>Gets the state of a payment.</summary>
    /// <param name="paymentId">The id of the payment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The payment; <c>null</c> if the API couldn't be asked.</returns>
    public async Task<NowPaymentsPayment?> GetPaymentAsync(long paymentId, CancellationToken cancellationToken)
    {
        var result = await this.CallAsync(HttpMethod.Get, "payment/" + paymentId.ToString(CultureInfo.InvariantCulture), null, cancellationToken).ConfigureAwait(false);
        return result is JsonObject payment ? Parse(payment) : null;
    }

    /// <summary>Checks the signature of an IPN callback.</summary>
    /// <param name="body">The raw body.</param>
    /// <param name="signature">The <c>x-nowpayments-sig</c> header.</param>
    /// <returns><c>true</c> if NOWPayments sent it.</returns>
    /// <remarks>
    /// The signature is the HMAC-SHA512 (hex) of the body with the IPN secret as key, after the body was
    /// written again with its object keys sorted, as JavaScript's <c>JSON.stringify</c> writes it.
    /// The example code of NOWPayments for Node.js turns arrays into objects with the keys "0", "1", ...,
    /// the ones for PHP and Python keep them as arrays and write other than ASCII characters as <c>\uXXXX</c>;
    /// all these forms are accepted (see <see cref="WriteSorted"/>). The description of our invoices is
    /// ASCII only, so that they all agree.
    /// </remarks>
    public bool IsValidSignature(byte[] body, string? signature)
    {
        var secret = this._options.CurrentValue.NowPaymentsIpnSecret.Trim();
        if (secret.Length == 0 || string.IsNullOrEmpty(signature))
        {
            return false;
        }

        byte[] given;
        try
        {
            given = Convert.FromHexString(signature.Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return false;
        }

        using (document)
        {
            var key = Encoding.UTF8.GetBytes(secret);
            (bool LikeNode, bool EscapeNonAscii)[] forms = [(true, false), (false, true), (false, false)];
            return forms.Any(form =>
            {
                var expected = HMACSHA512.HashData(key, Encoding.UTF8.GetBytes(WriteSorted(document.RootElement, form.LikeNode, form.EscapeNonAscii)));
                return CryptographicOperations.FixedTimeEquals(expected, given);
            });
        }
    }

    /// <summary>Reads a payment object of the API.</summary>
    /// <param name="payment">The payment object.</param>
    /// <returns>The payment.</returns>
    public static NowPaymentsPayment Parse(JsonObject payment) => new(
        ReadLong(payment["payment_id"]) ?? 0,
        ReadLong(payment["invoice_id"]),
        ReadString(payment["payment_status"]) ?? string.Empty,
        ReadString(payment["order_id"]),
        ReadDecimal(payment["pay_amount"]),
        ReadDecimal(payment["actually_paid"]),
        ReadString(payment["pay_currency"]),
        ReadLong(payment["parent_payment_id"]));

    /// <summary>Writes a JSON value with sorted object keys, the way <c>JSON.stringify</c> writes it.</summary>
    /// <param name="element">The value.</param>
    /// <param name="likeNode">
    /// Whether it's written like the Node.js example of NOWPayments: arrays become objects with the keys
    /// "0", "1", ..., and, as in every JavaScript object, keys which are array indexes come first in numeric
    /// order ("2" before "10"). Otherwise arrays stay arrays and all keys are sorted as text, like the
    /// PHP and Python examples do.
    /// </param>
    /// <param name="escapeNonAscii">Whether other than ASCII characters are written as <c>\uXXXX</c>, as PHP and Python do.</param>
    /// <returns>The JSON text.</returns>
    internal static string WriteSorted(JsonElement element, bool likeNode, bool escapeNonAscii)
    {
        var builder = new StringBuilder();
        Write(element);
        return builder.ToString();

        void Write(JsonElement value)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.Object:
                    // A key which occurs twice keeps its last value, like JSON.parse does.
                    var properties = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
                    foreach (var property in value.EnumerateObject())
                    {
                        properties[property.Name] = property.Value;
                    }

                    var sorted = properties.Select(p => (p.Key, p.Value));
                    WriteObject(likeNode
                        ? sorted.OrderBy(p => ArrayIndex(p.Key) is null).ThenBy(p => ArrayIndex(p.Key))
                        : sorted);
                    break;
                case JsonValueKind.Array when likeNode:
                    WriteObject(value.EnumerateArray().Select((item, index) => (index.ToString(CultureInfo.InvariantCulture), item)));
                    break;
                case JsonValueKind.Array:
                    builder.Append('[');
                    var first = true;
                    foreach (var item in value.EnumerateArray())
                    {
                        if (!first)
                        {
                            builder.Append(',');
                        }

                        first = false;
                        Write(item);
                    }

                    builder.Append(']');
                    break;
                case JsonValueKind.String:
                    WriteString(value.GetString()!);
                    break;
                default:
                    // Numbers keep the text in which NOWPayments wrote them; true, false and null are the same anyway.
                    builder.Append(value.GetRawText());
                    break;
            }
        }

        void WriteObject(IEnumerable<(string Key, JsonElement Value)> properties)
        {
            builder.Append('{');
            var first = true;
            foreach (var (key, value) in properties)
            {
                if (!first)
                {
                    builder.Append(',');
                }

                first = false;
                WriteString(key);
                builder.Append(':');
                Write(value);
            }

            builder.Append('}');
        }

        // JSON.stringify escapes only quotes, backslashes and control characters (and lone surrogates).
        // PHP and Python also escape every other than ASCII character, a surrogate pair as two escapes.
        void WriteString(string text)
        {
            builder.Append('"');
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\b': builder.Append("\\b"); break;
                    case '\f': builder.Append("\\f"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        var lone = (char.IsHighSurrogate(c) && (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1])))
                            || (char.IsLowSurrogate(c) && (i == 0 || !char.IsHighSurrogate(text[i - 1])));
                        if (c < ' ' || lone || (escapeNonAscii && c > '\u007f'))
                        {
                            builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(c);
                        }

                        break;
                }
            }

            builder.Append('"');
        }
    }

    /// <summary>Gets the value of a key which JavaScript treats as an array index: a canonical number below 2^32 - 1.</summary>
    private static uint? ArrayIndex(string key)
        => key.Length is > 0 and <= 10 && (key == "0" || key[0] != '0') && key.All(char.IsAsciiDigit)
            && uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < uint.MaxValue
            ? index
            : null;

    // NOWPayments writes ids sometimes as numbers and sometimes as strings, amounts as numbers or strings.
    private static string? ReadString(JsonNode? node)
        => node is JsonValue value && value.GetValueKind() is JsonValueKind.String or JsonValueKind.Number ? value.ToString() : null;

    private static long? ReadLong(JsonNode? node)
        => long.TryParse(ReadString(node), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static decimal? ReadDecimal(JsonNode? node)
        => decimal.TryParse(ReadString(node), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    private async Task<JsonNode?> CallAsync(HttpMethod method, string path, JsonObject? parameters, CancellationToken cancellationToken)
    {
        var options = this._options.CurrentValue;
        if (string.IsNullOrWhiteSpace(options.NowPaymentsApiKey))
        {
            return null;
        }

        try
        {
            using var request = new HttpRequestMessage(method, new Uri(new Uri(options.NowPaymentsApiUrl.TrimEnd('/') + "/"), path));
            request.Headers.Add("x-api-key", options.NowPaymentsApiKey.Trim());
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (parameters is not null)
            {
                request.Content = new StringContent(parameters.ToJsonString(), Encoding.UTF8, "application/json");
            }

            using var response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return JsonNode.Parse(text);
            }

            this._logger.LogError("NOWPayments {Method} {Path} failed with {Status}: {Body}", method, path, (int)response.StatusCode, text.Length > 300 ? text[..300] : text);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or UriFormatException)
        {
            this._logger.LogError(ex, "NOWPayments {Method} {Path} failed.", method, path);
        }

        return null;
    }
}
