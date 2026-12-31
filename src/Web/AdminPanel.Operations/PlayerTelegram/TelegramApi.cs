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

    /// <summary>The maximum length of the text which is shown after a button was pressed.</summary>
    private const int MaximumNoticeLength = 200;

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

    /// <summary>Sends a message to a chat.</summary>
    /// <param name="message">The message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async ValueTask SendMessageAsync(TelegramMessage message, CancellationToken cancellationToken)
    {
        var arguments = new Dictionary<string, object>
        {
            ["chat_id"] = message.ChatId,
            ["text"] = message.Text,
            ["link_preview_options"] = new { is_disabled = true },
        };
        if (message.Buttons is { Count: > 0 } buttons)
        {
            arguments["reply_markup"] = CreateKeyboard(buttons);
        }

        await this.CallAsync("sendMessage", arguments, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Replaces the buttons of a message.</summary>
    /// <param name="chatId">The identifier of the chat.</param>
    /// <param name="messageId">The identifier of the message.</param>
    /// <param name="buttons">The buttons; empty, to remove them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async ValueTask ReplaceButtonsAsync(string chatId, long messageId, IReadOnlyList<TelegramButton> buttons, CancellationToken cancellationToken)
        => await this.CallAsync("editMessageReplyMarkup", new { chat_id = chatId, message_id = messageId, reply_markup = CreateKeyboard(buttons) }, cancellationToken).ConfigureAwait(false);

    /// <summary>Answers a pressed button. Until then, Telegram shows that it's still busy.</summary>
    /// <param name="queryId">The identifier of the press.</param>
    /// <param name="text">The text.</param>
    /// <param name="isAlert">If set to <c>true</c>, the text stays until it's closed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async ValueTask AnswerButtonAsync(string queryId, string text, bool isAlert, CancellationToken cancellationToken)
        => await this.CallAsync("answerCallbackQuery", new { callback_query_id = queryId, text = text.Length > MaximumNoticeLength ? text[..MaximumNoticeLength] : text, show_alert = isAlert }, cancellationToken).ConfigureAwait(false);

    private static object CreateKeyboard(IReadOnlyList<TelegramButton> buttons)
        => new { inline_keyboard = buttons.Select(button => new[] { button }).ToArray() };
}
