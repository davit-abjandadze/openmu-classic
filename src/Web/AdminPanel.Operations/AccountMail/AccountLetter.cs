// <copyright file="AccountLetter.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.AccountMail;

/// <summary>A letter to a player.</summary>
/// <param name="To">The address.</param>
/// <param name="Subject">The subject.</param>
/// <param name="Text">The content as plain text.</param>
/// <param name="Html">The content as HTML.</param>
public sealed record AccountLetter(string To, string Subject, string Text, string Html);
