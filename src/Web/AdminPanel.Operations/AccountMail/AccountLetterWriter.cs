// <copyright file="AccountLetterWriter.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.AccountMail;

using System.Globalization;
using System.Net;
using System.Resources;
using System.Text;

/// <summary>Writes the letters to players in their language.</summary>
/// <param name="settings">The settings.</param>
public sealed class AccountLetterWriter(AccountMailSettings settings)
{
    private static readonly ResourceManager Texts = new("MUnique.OpenMU.Web.AdminPanel.Operations.Properties.AccountLetters", typeof(AccountLetterWriter).Assembly);

    /// <summary>The languages of the website; the first one has no folder of its own there.</summary>
    private static readonly string[] Languages = ["en", "ru", "ka"];

    /// <summary>Writes the letter with which a player confirms the address.</summary>
    /// <param name="to">The address.</param>
    /// <param name="language">The language of the player on the website.</param>
    /// <param name="loginName">The login name of the account.</param>
    /// <param name="token">The token of the link.</param>
    /// <returns>The letter.</returns>
    public AccountLetter WriteConfirmation(string to, string? language, string loginName, string token)
        => this.Write(to, language, "Confirm", [(loginName, token)], "email");

    /// <summary>Writes the letter with which a player sets a new password.</summary>
    /// <param name="to">The address.</param>
    /// <param name="language">The language of the player on the website.</param>
    /// <param name="accounts">The login names of the accounts with this address and the tokens of their links.</param>
    /// <returns>The letter.</returns>
    public AccountLetter WriteRecovery(string to, string? language, IReadOnlyCollection<(string LoginName, string Token)> accounts)
        => this.Write(to, language, "Recover", accounts, "password");

    private AccountLetter Write(string to, string? language, string kind, IReadOnlyCollection<(string LoginName, string Token)> accounts, string linkName)
    {
        var index = Math.Max(0, Array.IndexOf(Languages, language));
        var culture = CultureInfo.GetCultureInfo(Languages[index]);
        string Get(string name, params object[] arguments) => string.Format(culture, Texts.GetString(kind + name, culture)!, arguments);

        // The token is behind the #, so the browser doesn't send it with the request of the page, and it gets into no log.
        var page = settings.SiteUrl.TrimEnd('/') + (index == 0 ? string.Empty : "/" + Languages[index]) + "/recover#" + linkName + "=";
        var subject = Get("Subject", settings.ServerName);
        var intro = Get("Text", settings.ServerName);
        var outro = Get("End");

        var text = new StringBuilder().Append(intro).Append("\n\n");
        var html = new StringBuilder("<!doctype html><html lang=\"").Append(Languages[index])
            .Append("\"><body style=\"margin:0;padding:24px;background:#f3f1ea;font:16px/1.5 Arial,sans-serif;color:#222\">")
            .Append("<div style=\"max-width:520px;margin:0 auto;padding:28px;background:#fff;border-radius:8px\">")
            .Append("<h1 style=\"margin:0 0 16px;font-size:22px\">").Append(WebUtility.HtmlEncode(settings.ServerName)).Append("</h1><p>")
            .Append(WebUtility.HtmlEncode(intro)).Append("</p>");
        foreach (var (loginName, token) in accounts)
        {
            var label = Get("Link", loginName);
            text.Append(label).Append(":\n").Append(page).Append(token).Append("\n\n");
            html.Append("<p><a href=\"").Append(WebUtility.HtmlEncode(page + token))
                .Append("\" style=\"display:inline-block;padding:12px 20px;background:#b3201c;color:#fff;border-radius:6px;text-decoration:none;font-weight:bold\">")
                .Append(WebUtility.HtmlEncode(label)).Append("</a></p>");
        }

        text.Append(outro).Append('\n');
        html.Append("<p style=\"color:#666;font-size:14px\">").Append(WebUtility.HtmlEncode(outro)).Append("</p></div></body></html>");
        return new AccountLetter(to, subject, text.ToString(), html.ToString());
    }
}
