// <copyright file="PlayerTelegramButtonResult.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;

/// <summary>The answer to a pressed button.</summary>
/// <param name="Notice">The text which is shown for a moment.</param>
/// <param name="IsAlert">If set to <c>true</c>, the text stays until it's closed.</param>
/// <param name="Buttons">The buttons which the message has from now on; <c>null</c>, if they stay as they are.</param>
/// <param name="Message">Another message, if one is needed.</param>
internal sealed record PlayerTelegramButtonResult(string Notice, bool IsAlert = false, IReadOnlyList<TelegramButton>? Buttons = null, TelegramMessage? Message = null);
