// <copyright file="TelegramApi.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;

using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;

/// <summary>Calls the methods of the Telegram Bot API.</summary>
/// <remarks>
/// The token is a part of the address. That's why it has its own <see cref="HttpClient"/>: the ones of the
/// <c>IHttpClientFactory</c> write the addresses into the log.
/// </remarks>
/// <param name="settings">The settings.</param>
internal sealed class TelegramApi(PlayerTelegramSettings settings) : IDisposable
{
    /// <summary>The seconds for which Telegram waits for a new message, before it answers without one.</summary>
    public const int PollSeconds = 50;

    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(PollSeconds + 20) };

    /// <inheritdoc />
    public void Dispose() => this._client.Dispose();

    /// <summary>Calls a method.</summary>
    /// <param name="method">The name of the method.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    /// <exception cref="TelegramApiException">Telegram refused the request.</exception>
    public async ValueTask<JsonNode?> CallAsync(string method, object arguments, CancellationToken cancellationToken)
    {
        // With its length: a proxy may not take a request in chunks.
        using var body = new StringContent(JsonSerializer.Serialize(arguments), Encoding.UTF8, "application/json");
        using var response = await this._client.PostAsync($"{settings.ApiUrl.TrimEnd('/')}/bot{settings.BotToken.Trim()}/{method}", body, cancellationToken).ConfigureAwait(false);
        var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        JsonNode? answer = null;
        try
        {
            answer = JsonNode.Parse(content);
        }
        catch (JsonException)
        {
            // E.g. an error page of a proxy; it's handled like an answer without a description.
        }

        if (response.IsSuccessStatusCode && (bool?)answer?["ok"] is true)
        {
            return answer["result"];
        }

        var retryAfter = (int?)answer?["parameters"]?["retry_after"] is { } seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;
        throw new TelegramApiException(response.StatusCode, (string?)answer?["description"] ?? "no description", retryAfter);
    }

    /// <summary>Sends a text to a chat.</summary>
    /// <param name="chatId">The identifier of the chat.</param>
    /// <param name="text">The text.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async ValueTask SendMessageAsync(string chatId, string text, CancellationToken cancellationToken)
        => await this.CallAsync("sendMessage", new { chat_id = chatId, text, link_preview_options = new { is_disabled = true } }, cancellationToken).ConfigureAwait(false);
}
