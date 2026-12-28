// <copyright file="TelegramApiException.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;

using System.Net;

/// <summary>Telegram refused a request.</summary>
/// <param name="statusCode">The status code.</param>
/// <param name="description">The description of Telegram, e.g. that the user blocked the bot. It never contains the token.</param>
/// <param name="retryAfter">The time after which the request may be repeated, if there were too many.</param>
internal sealed class TelegramApiException(HttpStatusCode statusCode, string description, TimeSpan? retryAfter) : Exception($"{(int)statusCode}: {description}")
{
    /// <summary>Gets the status code.</summary>
    public HttpStatusCode StatusCode { get; } = statusCode;

    /// <summary>Gets the time after which the request may be repeated, if there were too many.</summary>
    public TimeSpan? RetryAfter { get; } = retryAfter;
}
