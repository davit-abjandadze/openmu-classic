// <copyright file="PlayerTelegramTexts.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations.PlayerTelegram;

using System.Globalization;
using System.Resources;

/// <summary>The texts of the Telegram bot in the languages of the website.</summary>
internal static class PlayerTelegramTexts
{
    /// <summary>The languages of the website; the first one is used for all others.</summary>
    public static readonly IReadOnlyList<string> Languages = ["en", "ru", "ka"];

    private static readonly ResourceManager Texts = new("MUnique.OpenMU.Web.AdminPanel.Operations.Properties.PlayerTelegram", typeof(PlayerTelegramTexts).Assembly);

    /// <summary>Gets one of the <see cref="Languages"/>.</summary>
    /// <param name="language">The wanted language, e.g. <c>ru</c> or <c>ru-RU</c>.</param>
    /// <returns>The language.</returns>
    public static string GetLanguage(string? language)
        => Languages.FirstOrDefault(known => language?.Split('-', '_')[0].Equals(known, StringComparison.OrdinalIgnoreCase) is true) ?? Languages[0];

    /// <summary>Gets a text.</summary>
    /// <param name="language">One of the <see cref="Languages"/>.</param>
    /// <param name="name">The name of the text.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The text.</returns>
    public static string Get(string language, string name, params object[] arguments)
    {
        var culture = CultureInfo.GetCultureInfo(language);
        return string.Format(culture, Texts.GetString(name, culture)!, arguments);
    }

    /// <summary>Gets the address of the account page of the website.</summary>
    /// <param name="siteUrl">The address of the website.</param>
    /// <param name="language">One of the <see cref="Languages"/>.</param>
    /// <returns>The address.</returns>
    public static string GetAccountPage(string siteUrl, string language)
        => siteUrl.TrimEnd('/') + (language == Languages[0] ? string.Empty : "/" + language) + "/account";
}
