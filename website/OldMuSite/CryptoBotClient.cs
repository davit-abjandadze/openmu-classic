namespace OldMu.Site;

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

/// <summary>An invoice of the CryptoBot.</summary>
/// <param name="InvoiceId">The id of the invoice.</param>
/// <param name="Status">The state: <c>active</c>, <c>paid</c> or <c>expired</c>.</param>
/// <param name="PayUrl">The link which opens the payment in Telegram.</param>
/// <param name="Payload">The id of our order, which was sent with the invoice.</param>
public sealed record CryptoBotInvoice(long InvoiceId, string Status, string? PayUrl, string? Payload);

/// <summary>
/// Talks to the Crypto Pay API of the CryptoBot (@CryptoBot in Telegram): <c>createInvoice</c> and <c>getInvoices</c>.
/// </summary>
/// <remarks>
/// The API token is created in the bot (Crypto Pay → Create App) and set as <c>Site__CryptoBotToken</c>.
/// The bot calls the webhook when an invoice is paid; <see cref="DonationWorker"/> also asks for the
/// state of open invoices, so a payment is noticed even when the webhook doesn't reach the site.
/// </remarks>
public sealed class CryptoBotClient
{
    /// <summary>How long an invoice can be paid.</summary>
    public static readonly TimeSpan InvoiceLifetime = TimeSpan.FromHours(2);

    private readonly HttpClient _client;
    private readonly IOptionsMonitor<SiteOptions> _options;
    private readonly ILogger<CryptoBotClient> _logger;

    /// <summary>Initializes a new instance of the <see cref="CryptoBotClient"/> class.</summary>
    /// <param name="client">The http client.</param>
    /// <param name="options">The site options.</param>
    /// <param name="logger">The logger.</param>
    public CryptoBotClient(HttpClient client, IOptionsMonitor<SiteOptions> options, ILogger<CryptoBotClient> logger)
    {
        this._client = client;
        this._options = options;
        this._logger = logger;
    }

    /// <summary>Gets a value indicating whether an API token is set.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(this._options.CurrentValue.CryptoBotToken);

    /// <summary>Creates an invoice in USD, which is paid in one of the accepted crypto currencies.</summary>
    /// <param name="amountUsd">The amount.</param>
    /// <param name="assets">The accepted crypto currencies, comma separated.</param>
    /// <param name="description">The text which the donor sees in the bot.</param>
    /// <param name="orderId">The id of the order, which comes back with the payment.</param>
    /// <param name="returnUrl">The page to which the button after the payment leads.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The invoice; <c>null</c> if it couldn't be created.</returns>
    public async Task<CryptoBotInvoice?> CreateInvoiceAsync(decimal amountUsd, string assets, string description, string orderId, string? returnUrl, CancellationToken cancellationToken)
    {
        var parameters = new JsonObject
        {
            ["currency_type"] = "fiat",
            ["fiat"] = "USD",
            ["amount"] = amountUsd.ToString("0.##", CultureInfo.InvariantCulture),
            ["accepted_assets"] = assets,
            ["description"] = description,
            ["payload"] = orderId,
            ["expires_in"] = (int)InvoiceLifetime.TotalSeconds,
            ["allow_comments"] = false,
            ["allow_anonymous"] = true,
        };
        if (!string.IsNullOrEmpty(returnUrl))
        {
            parameters["paid_btn_name"] = "callback";
            parameters["paid_btn_url"] = returnUrl;
        }

        var result = await this.CallAsync("createInvoice", parameters, cancellationToken).ConfigureAwait(false);
        return result is JsonObject invoice ? Parse(invoice) : null;
    }

    /// <summary>Gets the state of invoices.</summary>
    /// <param name="invoiceIds">The invoice ids.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The invoices; <c>null</c> if the API couldn't be asked.</returns>
    public async Task<List<CryptoBotInvoice>?> GetInvoicesAsync(IReadOnlyCollection<long> invoiceIds, CancellationToken cancellationToken)
    {
        var parameters = new JsonObject
        {
            ["invoice_ids"] = string.Join(',', invoiceIds),
            ["count"] = invoiceIds.Count,
        };
        var result = await this.CallAsync("getInvoices", parameters, cancellationToken).ConfigureAwait(false);
        return (result?["items"] as JsonArray)?.OfType<JsonObject>().Select(Parse).ToList();
    }

    /// <summary>Checks the signature of a webhook call.</summary>
    /// <param name="body">The raw body.</param>
    /// <param name="signature">The <c>crypto-pay-api-signature</c> header.</param>
    /// <returns><c>true</c> if the CryptoBot sent it.</returns>
    /// <remarks>The signature is the HMAC-SHA256 of the body, with the SHA256 of the API token as key.</remarks>
    public bool IsValidSignature(byte[] body, string? signature)
    {
        if (!this.IsConfigured || string.IsNullOrEmpty(signature))
        {
            return false;
        }

        var key = SHA256.HashData(Encoding.UTF8.GetBytes(this._options.CurrentValue.CryptoBotToken.Trim()));
        var expected = HMACSHA256.HashData(key, body);
        try
        {
            return CryptographicOperations.FixedTimeEquals(expected, Convert.FromHexString(signature));
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Reads an invoice object of the API.</summary>
    /// <param name="invoice">The invoice object.</param>
    /// <returns>The invoice.</returns>
    public static CryptoBotInvoice Parse(JsonObject invoice) => new(
        (long?)invoice["invoice_id"] ?? 0,
        (string?)invoice["status"] ?? string.Empty,
        (string?)(invoice["bot_invoice_url"] ?? invoice["pay_url"]),
        (string?)invoice["payload"]);

    private async Task<JsonNode?> CallAsync(string method, JsonObject parameters, CancellationToken cancellationToken)
    {
        var options = this._options.CurrentValue;
        if (!this.IsConfigured)
        {
            return null;
        }

        var baseUrl = options.CryptoBotTestnet ? "https://testnet-pay.crypt.bot/api/" : "https://pay.crypt.bot/api/";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, baseUrl + method);
            request.Headers.Add("Crypto-Pay-API-Token", options.CryptoBotToken.Trim());
            request.Content = new StringContent(parameters.ToJsonString(), Encoding.UTF8, "application/json");
            using var response = await this._client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var answer = JsonNode.Parse(text);
            if ((bool?)answer?["ok"] == true)
            {
                return answer!["result"];
            }

            this._logger.LogError("CryptoBot {Method} failed with {Status}: {Body}", method, (int)response.StatusCode, text);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            this._logger.LogError(ex, "CryptoBot {Method} failed.", method);
        }

        return null;
    }
}
