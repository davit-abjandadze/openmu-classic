// <copyright file="TelegramMessage.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;

/// <summary>A message to a chat.</summary>
/// <param name="ChatId">The identifier of the chat.</param>
/// <param name="Text">The text.</param>
/// <param name="Buttons">The buttons below it, each in its own row.</param>
internal sealed record TelegramMessage(string ChatId, string Text, IReadOnlyList<TelegramButton>? Buttons = null);
