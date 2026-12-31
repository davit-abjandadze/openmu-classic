// <copyright file="TelegramButton.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;

using System.Text.Json.Serialization;

/// <summary>A button below a message.</summary>
/// <param name="Text">The text.</param>
/// <param name="Data">What the bot gets when the button is pressed; at most 64 bytes.</param>
/// <param name="Url">The address which the button opens, in place of the data.</param>
internal sealed record TelegramButton(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("callback_data"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Data = null,
    [property: JsonPropertyName("url"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Url = null);
