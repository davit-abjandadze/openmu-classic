namespace OldMu.Site;

/// <summary>
/// Settings of the website, from the <c>Site</c> section (environment: <c>Site__ApiKey</c>, ...).
/// </summary>
public sealed class SiteOptions
{
    /// <summary>Base address of the game server's admin panel API, e.g. <c>http://openmu-startup:8080</c>.</summary>
    public string ApiUrl { get; set; } = "http://localhost:8080";

    /// <summary>API key with the operator role, created in the admin panel (API keys page).</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Where the "Download" button points to.</summary>
    public string DownloadUrl { get; set; } = string.Empty;

    /// <summary>Where the "Discord" button points to; hidden when empty.</summary>
    public string DiscordUrl { get; set; } = string.Empty;

    /// <summary>
    /// Speed in Mbit/s which all running downloads of the game files (<c>/updates/</c> and <c>/OldMu.zip</c>)
    /// share; 0 = no limit. The rest of the line stays free for the game server.
    /// </summary>
    public int DownloadMegabitsPerSecond { get; set; } = 60;

    /// <summary>Folder for the registration log which keeps the per-IP limits across restarts.</summary>
    public string DataDirectory { get; set; } = "data";

    /// <summary>
    /// Leading zero bits of the proof of work which the browser solves before it may register.
    /// Every bit doubles the work: 21 takes a PC about a second and a phone a few seconds.
    /// </summary>
    public int ProofOfWorkBits { get; set; } = 21;

    /// <summary>A form sent sooner than this after the page got its challenge is refused.</summary>
    public int MinimumFormSeconds { get; set; } = 3;

    /// <summary>Accounts which one IP address (an IPv6 /64 network) may create per 24 hours; 0 = no such limit.</summary>
    public int AccountsPerIpPerDay { get; set; }

    /// <summary>Accounts which one IP address may create in a row, before it has to wait <see cref="MinutesBetweenAccountsPerIp"/>.</summary>
    public int AccountsPerIpInARow { get; set; } = 3;

    /// <summary>
    /// Minutes which one IP address has to wait after <see cref="AccountsPerIpInARow"/> new accounts.
    /// The count also starts again after this time without a new account.
    /// </summary>
    public int MinutesBetweenAccountsPerIp { get; set; } = 10;

    /// <summary>
    /// Accounts which all visitors together may create per hour; 0 = no such limit.
    /// It closes the registration for everybody, so only set it against a flood through many proxies.
    /// </summary>
    public int AccountsPerHourTotal { get; set; }

    /// <summary>
    /// Whether the client address is taken from <c>X-Forwarded-For</c>. Only switch it on when the
    /// site runs behind a reverse proxy (Caddy, nginx), otherwise visitors could fake their address.
    /// </summary>
    public bool TrustForwardedHeaders { get; set; }

    /// <summary>
    /// Password of the donation admin page (<c>/admin</c>); the page is switched off while it's empty.
    /// Use a long random one: whoever knows it can confirm payments.
    /// </summary>
    public string AdminPassword { get; set; } = string.Empty;

    /// <summary>API token of the CryptoBot app (@CryptoBot → Crypto Pay → My Apps); crypto payments are off while it's empty.</summary>
    public string CryptoBotToken { get; set; } = string.Empty;

    /// <summary>Whether the token is one of the CryptoBot test network (@CryptoTestnetBot), for trying it without real money.</summary>
    public bool CryptoBotTestnet { get; set; }

    /// <summary>
    /// API key of NOWPayments, created in its dashboard; crypto payments through NOWPayments are off
    /// while it, the IPN secret or the public address is empty.
    /// </summary>
    public string NowPaymentsApiKey { get; set; } = string.Empty;

    /// <summary>IPN secret of NOWPayments (payment settings of its dashboard; shown only once), which signs its callbacks.</summary>
    public string NowPaymentsIpnSecret { get; set; } = string.Empty;

    /// <summary>Base address of the NOWPayments API; <c>https://api-sandbox.nowpayments.io/v1/</c> for its sandbox, which needs a sandbox account.</summary>
    public string NowPaymentsApiUrl { get; set; } = "https://api.nowpayments.io/v1/";

    /// <summary>
    /// Public address of the site, e.g. <c>https://oldmu.evote.ge</c>, for the button which leads back
    /// from the CryptoBot or NOWPayments after a payment, and for the callbacks of NOWPayments.
    /// Without it, the CryptoBot shows no such button and NOWPayments is off.
    /// </summary>
    public string PublicUrl { get; set; } = string.Empty;

    /// <summary>Token of the Telegram bot (@BotFather) which tells the admin about donations and messages of visitors; no messages while it's empty.</summary>
    public string TelegramBotToken { get; set; } = string.Empty;

    /// <summary>The chat to which the bot writes: the id of the admin's chat with the bot, which opens with Start.</summary>
    public string TelegramChatId { get; set; } = string.Empty;

    /// <summary>The address of the Telegram Bot API; another one is only for tests.</summary>
    public string TelegramApiUrl { get; set; } = "https://api.telegram.org";
}
