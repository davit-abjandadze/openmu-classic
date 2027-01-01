namespace OldMu.Site;

/// <summary>How a donation is paid.</summary>
public enum PaymentMethod
{
    /// <summary>A bank transfer to the account at the Bank of Georgia, in GEL, with the order code as purpose.</summary>
    Bog,

    /// <summary>An invoice of the CryptoBot in Telegram, priced in USD and paid in crypto; confirmed automatically.</summary>
    CryptoBot,

    /// <summary>
    /// An invoice of NOWPayments, priced in USD and paid in crypto from any wallet or exchange; confirmed automatically.
    /// </summary>
    NowPayments,

    /// <summary>A PayPal payment in USD with the order code as its note; an admin confirms it by hand.</summary>
    PayPal,

    /// <summary>
    /// A payment in RUB on the page of lava.top (Russian cards and SBP) with the order code as its comment; an admin
    /// confirms it by hand.
    /// </summary>
    LavaTop,

    /// <summary>Mu Coins of the balance of the account; they are taken with the order, so it needs no confirmation.</summary>
    MuCoin,

    /// <summary>No payment: an admin changed the balance of an account.</summary>
    Correction,
}

/// <summary>The state of a donation order.</summary>
public enum OrderStatus
{
    /// <summary>The order waits for the payment.</summary>
    Pending,

    /// <summary>The payment arrived; the reward is sent to the game server as soon as it can be.</summary>
    Paid,

    /// <summary>The game server gave the reward.</summary>
    Delivered,

    /// <summary>The order was cancelled; nothing is given.</summary>
    Cancelled,

    /// <summary>The invoice expired without a payment.</summary>
    Expired,

    /// <summary>
    /// The game server refused the reward, e.g. because the character was deleted, so nothing was given.
    /// An admin sends it again or cancels the order.
    /// </summary>
    Failed,

    /// <summary>
    /// The game server didn't answer while giving the reward, so it may or may not have been given.
    /// An admin checks the account and marks the order as delivered or sends it again.
    /// </summary>
    Uncertain,
}

/// <summary>
/// Something which can be bought: either Mu Coins, which are paid with money and go to the balance of the account,
/// or a service (all the others), which the player pays with these Mu Coins.
/// </summary>
public sealed class DonationPackage
{
    /// <summary>Gets or sets the identifier, which orders refer to, e.g. <c>vip7</c>.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the name which donors see.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the days of VIP status which the package gives; <c>0</c> for none.</summary>
    public int VipDays { get; set; }

    /// <summary>Gets or sets the Mu Coins which the package adds to the balance; <c>0</c> for a service.</summary>
    public int Coins { get; set; }

    /// <summary>
    /// Gets or sets the days of Legend status (aura and chat, no strength) which the package gives; <c>0</c> for none.
    /// A package can give VIP and Legend days together.
    /// </summary>
    public int LegendDays { get; set; }

    /// <summary>
    /// Gets or sets the days of the PvE buff (more damage to monsters and bosses, less from them) which the package gives;
    /// <c>0</c> for none. A package can give VIP days together with it, but not Legend days.
    /// </summary>
    public int PveDays { get; set; }

    /// <summary>
    /// Gets or sets the number of Magic Backpacks which the package gives; <c>0</c> for a package with days.
    /// Each unlocks one inventory extension of the character.
    /// </summary>
    public int Backpacks { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the package gives a character another name. It gives nothing else, and
    /// only players who are signed in can choose it, for a character of their own account.
    /// </summary>
    public bool NameChange { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the package gives a character another class. Like <see cref="NameChange"/>,
    /// it gives nothing else and is only for a character of the own account.
    /// </summary>
    public bool ClassChange { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the package gives the account the second page of the vault. It gives nothing
    /// else, and each account can get it once.
    /// </summary>
    public bool VaultExpansion { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the package unlocks the return to the hunting grounds (the buttons of the
    /// Telegram bot) for the account. It gives nothing else, and each account can get it once.
    /// </summary>
    public bool FarmReturn { get; set; }

    /// <summary>Gets or sets the price of a service in Mu Coins; without one, the service isn't for sale.</summary>
    public int PriceCoins { get; set; }

    /// <summary>Gets or sets the price of Mu Coins for a transfer to the Georgian bank account.</summary>
    public decimal PriceGel { get; set; }

    /// <summary>Gets or sets the price of Mu Coins for a crypto invoice (paid in crypto at the rate of its provider) and for a PayPal payment.</summary>
    public decimal PriceUsd { get; set; }

    /// <summary>
    /// Gets or sets the price of Mu Coins for a payment through lava.top. Without one, the package can't be paid
    /// this way, but still with the other methods.
    /// </summary>
    public decimal PriceRub { get; set; }

    /// <summary>Gets or sets a value indicating whether donors can choose the package.</summary>
    public bool Active { get; set; } = true;
}

/// <summary>The account at the Bank of Georgia.</summary>
public sealed class BankAccountSettings
{
    /// <summary>Gets or sets a value indicating whether donors can choose this method.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets the IBAN.</summary>
    public string Iban { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the account holder.</summary>
    public string Holder { get; set; } = string.Empty;

    /// <summary>Gets or sets the SWIFT/BIC code, for transfers from abroad.</summary>
    public string Bic { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the bank.</summary>
    public string Bank { get; set; } = string.Empty;
}

/// <summary>The CryptoBot payment method; the API token itself is a secret of the site options.</summary>
public sealed class CryptoBotSettings
{
    /// <summary>Gets or sets a value indicating whether donors can choose this method.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets the crypto currencies which the invoice accepts, comma separated.</summary>
    public string Assets { get; set; } = "USDT,TON,BTC,ETH,LTC,TRX";
}

/// <summary>
/// The NOWPayments method; the API key and the IPN secret are secrets of the site options, and the
/// crypto currencies which the invoice page offers are chosen in the NOWPayments dashboard.
/// </summary>
public sealed class NowPaymentsSettings
{
    /// <summary>Gets or sets a value indicating whether donors can choose this method.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the smallest package price (USD) for which donors can choose this method. NOWPayments refuses
    /// payments below its own minimum, which depends on the coin and its network fees (about 10-14 USD in December 2026).
    /// </summary>
    public decimal MinimumUsd { get; set; } = 15;
}

/// <summary>
/// The PayPal account. There is no connection to PayPal: the donor pays by the PayPal.Me link or to the e-mail
/// address, writes the order code into the note, and an admin confirms the payment, as with a bank transfer.
/// </summary>
public sealed class PayPalSettings
{
    /// <summary>Gets or sets a value indicating whether donors can choose this method.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets the name of the PayPal.Me link, e.g. <c>OldMu</c> of <c>paypal.me/OldMu</c>; empty for none.</summary>
    public string MeName { get; set; } = string.Empty;

    /// <summary>Gets or sets the e-mail address which receives the payments; empty to show only the link.</summary>
    public string Email { get; set; } = string.Empty;
}

/// <summary>
/// The page at lava.top for payments from Russia. There is no connection to lava.top: the donor opens the page, enters
/// the amount and writes the order code into the comment, and an admin confirms the payment, as with PayPal.
/// </summary>
public sealed class LavaTopSettings
{
    /// <summary>Gets or sets a value indicating whether donors can choose this method.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets the link to the page, e.g. <c>https://lava.top/...</c>.</summary>
    public string Url { get; set; } = string.Empty;
}

/// <summary>The settings of the donation page, which the admin page edits.</summary>
public sealed class DonationSettings
{
    /// <summary>Gets or sets the packages.</summary>
    public List<DonationPackage> Packages { get; set; } = [];

    /// <summary>Gets or sets the Georgian bank account.</summary>
    public BankAccountSettings Bog { get; set; } = new() { Bank = "Bank of Georgia", Bic = "BAGAGE22" };

    /// <summary>Gets or sets the CryptoBot method.</summary>
    public CryptoBotSettings CryptoBot { get; set; } = new();

    /// <summary>Gets or sets the NOWPayments method.</summary>
    public NowPaymentsSettings NowPayments { get; set; } = new();

    /// <summary>Gets or sets the PayPal account.</summary>
    public PayPalSettings PayPal { get; set; } = new();

    /// <summary>Gets or sets the page at lava.top.</summary>
    public LavaTopSettings LavaTop { get; set; } = new();

    /// <summary>Creates the settings of a new site, with example packages.</summary>
    /// <returns>The settings.</returns>
    public static DonationSettings CreateDefault() => new()
    {
        Packages =
        [
            new() { Id = "coins50", Name = "50 Mu Coin", Coins = 50, PriceGel = 8, PriceUsd = 5 },
            new() { Id = "coins100", Name = "100 Mu Coin", Coins = 100, PriceGel = 15, PriceUsd = 10 },
            new() { Id = "coins200", Name = "200 Mu Coin", Coins = 200, PriceGel = 30, PriceUsd = 20 },
            new() { Id = "vip7", Name = "VIP 7 days", VipDays = 7, PriceCoins = 100 },
            new() { Id = "vip30", Name = "VIP 30 days", VipDays = 30, PriceCoins = 350 },
            new() { Id = "legend30", Name = "Legend 30 days", LegendDays = 30, PriceCoins = 100 },
            // The PvE buff is off sale since 2027-01-01; its parts of donate.html and account.html (in all languages) and its button in admin.html are commented out, too:
            // new() { Id = "pve1", Name = "PvE buff 1 day", PveDays = 1, PriceCoins = 20 },
            // new() { Id = "pve7", Name = "PvE buff 7 days", PveDays = 7, PriceCoins = 70 },
            // new() { Id = "vip7pve7", Name = "VIP + PvE buff 7 days", VipDays = 7, PveDays = 7, PriceCoins = 150 },
            new() { Id = "backpack", Name = "Magic Backpack", Backpacks = 1, PriceCoins = 50 },
            new() { Id = "vault", Name = "Vault expansion", VaultExpansion = true, PriceCoins = 100 },
            new() { Id = "farm", Name = "Farm Return", FarmReturn = true, PriceCoins = 200 },
            new() { Id = "name", Name = "Name change", NameChange = true, PriceCoins = 100 },
            new() { Id = "class", Name = "Class change", ClassChange = true, PriceCoins = 200 },
        ],
    };
}

/// <summary>
/// An order: Mu Coins for money, a service for Mu Coins, or a correction of the balance by an admin. The balances of the
/// accounts aren't kept anywhere, they are the sum of these orders (see <see cref="DonationStore.GetCoinBalance"/>).
/// Older orders are services which were paid with money.
/// </summary>
public sealed class DonationOrder
{
    /// <summary>The <see cref="Currency"/> of the orders which are paid with Mu Coins.</summary>
    public const string CoinCurrency = "MUC";

    /// <summary>Gets or sets the secret identifier, with which the donor sees the order.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the short code which the donor writes into the purpose of the transfer.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the character whose account gets the reward; empty for Mu Coins.</summary>
    public string Character { get; set; } = string.Empty;

    /// <summary>Gets or sets the package identifier.</summary>
    public string PackageId { get; set; } = string.Empty;

    /// <summary>Gets or sets the package name at the time of the order.</summary>
    public string PackageName { get; set; } = string.Empty;

    /// <summary>Gets or sets the Mu Coins which the order adds to the balance; only a correction can have less than 0.</summary>
    public int Coins { get; set; }

    /// <summary>Gets or sets the VIP days at the time of the order.</summary>
    public int VipDays { get; set; }

    /// <summary>Gets or sets the Legend days at the time of the order.</summary>
    public int LegendDays { get; set; }

    /// <summary>Gets or sets the days of the PvE buff at the time of the order.</summary>
    public int PveDays { get; set; }

    /// <summary>Gets or sets the Magic Backpacks at the time of the order.</summary>
    public int Backpacks { get; set; }

    /// <summary>Gets or sets a value indicating whether the order is for the second page of the vault.</summary>
    public bool VaultExpansion { get; set; }

    /// <summary>Gets or sets a value indicating whether the order is for the return to the hunting grounds.</summary>
    public bool FarmReturn { get; set; }

    /// <summary>Gets or sets the new name for the character; <c>null</c> if the order isn't for a name change.</summary>
    public string? NewName { get; set; }

    /// <summary>
    /// Gets or sets the new class for the character, e.g. <c>Dark Wizard</c>; <c>null</c> if the order isn't for a class change.
    /// After the change it's the class which the character has, so with finished class quests <c>Soul Master</c>.
    /// </summary>
    public string? NewClass { get; set; }

    /// <summary>Gets or sets the payment method.</summary>
    public PaymentMethod Method { get; set; }

    /// <summary>Gets or sets the amount to pay.</summary>
    public decimal Amount { get; set; }

    /// <summary>Gets or sets the currency of the amount: GEL, USD, RUB or <see cref="CoinCurrency"/>.</summary>
    public string Currency { get; set; } = string.Empty;

    /// <summary>Gets or sets the state.</summary>
    public OrderStatus Status { get; set; }

    /// <summary>Gets or sets when the order was made (UTC).</summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>Gets or sets when the payment was confirmed (UTC).</summary>
    public DateTime? PaidUtc { get; set; }

    /// <summary>Gets or sets when the reward was given (UTC).</summary>
    public DateTime? DeliveredUtc { get; set; }

    /// <summary>Gets or sets the end of the VIP status after the reward (UTC).</summary>
    public DateTime? VipUntilUtc { get; set; }

    /// <summary>Gets or sets the end of the Legend status after the reward (UTC).</summary>
    public DateTime? LegendUntilUtc { get; set; }

    /// <summary>Gets or sets the end of the PvE buff after the reward (UTC).</summary>
    public DateTime? PveUntilUtc { get; set; }

    /// <summary>Gets or sets the inventory extensions of the character after the reward.</summary>
    public int? InventoryExtensions { get; set; }

    /// <summary>
    /// Gets or sets the login name of the account. Orders for Mu Coins and orders paid with them have it from the start,
    /// because only signed in players can make them; the older ones got it with the reward.
    /// </summary>
    public string? LoginName { get; set; }

    /// <summary>Gets or sets the invoice of the CryptoBot or of NOWPayments.</summary>
    public long? InvoiceId { get; set; }

    /// <summary>Gets or sets the link to pay the invoice.</summary>
    public string? PayUrl { get; set; }

    /// <summary>
    /// Gets or sets the NOWPayments payment of the invoice which was heard of last; one is created
    /// for each crypto currency which the donor chooses on the invoice page.
    /// </summary>
    public long? PaymentId { get; set; }

    /// <summary>Gets or sets the state of that payment at NOWPayments, e.g. <c>confirming</c>.</summary>
    public string? PaymentStatus { get; set; }

    /// <summary>Gets or sets the last problem with the order, for the admin.</summary>
    public string? LastError { get; set; }

    /// <summary>Gets or sets who changed the order last and how, for the admin.</summary>
    public string? Note { get; set; }

    /// <summary>
    /// Gets or sets what the page made up for this purchase, so that sending it twice (a double click, a lost answer)
    /// doesn't take the Mu Coins twice.
    /// </summary>
    public string? RequestId { get; set; }

    /// <summary>Gets or sets the address of the donor (the counted key, see <see cref="RegistrationLimiter.GetKey"/>).</summary>
    public string Ip { get; set; } = string.Empty;
}
