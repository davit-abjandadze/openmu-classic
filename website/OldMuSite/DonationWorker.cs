namespace OldMu.Site;

using System.Globalization;

/// <summary>
/// Notices paid CryptoBot and NOWPayments invoices and gives the rewards of paid orders through the game server API.
/// </summary>
/// <remarks>
/// Bought Mu Coins don't need the game server: they are on the balance in the moment in which the payment is confirmed.
/// Only this worker gives rewards, one order after the other, so an order is never rewarded twice
/// by two requests at the same time. It runs every half minute, and right away when it's woken up
/// after a payment was confirmed. A reward for an online account waits until the player has logged out,
/// because the server only changes offline accounts. Meanwhile it runs every few seconds, because a player
/// who left to get the reward is often back in the game within half a minute.
/// </remarks>
public sealed class DonationWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    /// <summary>The interval while an order waits for its player to log out.</summary>
    private static readonly TimeSpan LogoutInterval = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How far the states of a NOWPayments payment are along; a payment of the same invoice which is
    /// less far doesn't replace the one which the order follows. The states which aren't listed (expired,
    /// failed, refunded) are less far than all of these.
    /// </summary>
    private static readonly string[] PaymentProgress = ["waiting", "confirming", "confirmed", "sending", "partially_paid", "finished"];

    private readonly DonationStore _store;
    private readonly CryptoBotClient _cryptoBot;
    private readonly NowPaymentsClient _nowPayments;
    private readonly IServiceScopeFactory _scopes;
    private readonly TelegramNotifier _telegram;
    private readonly ILogger<DonationWorker> _logger;
    private readonly SemaphoreSlim _wakeUp = new(0);

    /// <summary>Initializes a new instance of the <see cref="DonationWorker"/> class.</summary>
    /// <param name="store">The order store.</param>
    /// <param name="cryptoBot">The CryptoBot client.</param>
    /// <param name="nowPayments">The NOWPayments client.</param>
    /// <param name="scopes">Creates the scopes for the game server API client.</param>
    /// <param name="telegram">Tells the admin about payments, rewards and problems.</param>
    /// <param name="logger">The logger.</param>
    public DonationWorker(DonationStore store, CryptoBotClient cryptoBot, NowPaymentsClient nowPayments, IServiceScopeFactory scopes, TelegramNotifier telegram, ILogger<DonationWorker> logger)
    {
        this._store = store;
        this._cryptoBot = cryptoBot;
        this._nowPayments = nowPayments;
        this._scopes = scopes;
        this._telegram = telegram;
        this._logger = logger;
    }

    /// <summary>Marks an order as paid, if it waits for the payment. Mu Coins are on the balance with this.</summary>
    /// <param name="store">The order store.</param>
    /// <param name="id">The id of the order.</param>
    /// <param name="note">Who confirmed the payment.</param>
    /// <returns>The paid order; <c>null</c> if it didn't wait for a payment.</returns>
    public static DonationOrder? MarkPaid(DonationStore store, string id, string note)
        => store.Update(id, [OrderStatus.Pending, OrderStatus.Expired], order => SetPaid(order, note));

    /// <summary>Lets the worker run now instead of at its next interval.</summary>
    public void WakeUp()
    {
        if (this._wakeUp.CurrentCount == 0)
        {
            this._wakeUp.Release();
        }
    }

    /// <summary>
    /// Takes over the state of a NOWPayments payment for its order: <c>finished</c> marks it as paid,
    /// <c>partially_paid</c>, <c>failed</c> and <c>refunded</c> are noted for the admin, and the others
    /// are shown to the donor.
    /// </summary>
    /// <param name="order">The order of the invoice of the payment.</param>
    /// <param name="payment">The payment.</param>
    /// <param name="source">Where the state comes from, for the note of the order.</param>
    public void Apply(DonationOrder order, NowPaymentsPayment payment, string source)
    {
        var isNews = false;
        var changed = this._store.Update(order.Id, [OrderStatus.Pending, OrderStatus.Expired], o =>
        {
            // The donor may have chosen another currency on the invoice page meanwhile; the order keeps
            // following the payment which is further along.
            if (o.PaymentId is { } followed && followed != payment.PaymentId
                && Array.IndexOf(PaymentProgress, payment.Status) < Array.IndexOf(PaymentProgress, o.PaymentStatus))
            {
                return;
            }

            isNews = o.PaymentId != payment.PaymentId || o.PaymentStatus != payment.Status;
            o.PaymentId = payment.PaymentId;
            o.PaymentStatus = payment.Status;
            switch (payment.Status)
            {
                case "finished":
                    SetPaid(o, $"{source}: payment {payment.PaymentId} finished ({payment.ActuallyPaid?.ToString(CultureInfo.InvariantCulture)} {payment.PayCurrency})");
                    break;
                case "partially_paid":
                    o.LastError = $"Partially paid: {payment.ActuallyPaid?.ToString(CultureInfo.InvariantCulture)} of {payment.PayAmount?.ToString(CultureInfo.InvariantCulture)} {payment.PayCurrency} (payment {payment.PaymentId}). Check NOWPayments; confirm or cancel by hand.";
                    break;
                case "failed" or "refunded":
                    o.LastError = $"NOWPayments payment {payment.PaymentId} {payment.Status}.";
                    break;
                case "expired" when o.Status == OrderStatus.Pending:
                    o.Status = OrderStatus.Expired;
                    break;
            }
        });

        if (changed is null || !isNews)
        {
            return;
        }

        this._logger.LogInformation("Order {Code}: NOWPayments payment {Payment} is {Status} ({Source}).", order.Code, payment.PaymentId, payment.Status, source);
        if (changed.Status is OrderStatus.Paid or OrderStatus.Delivered)
        {
            this._telegram.OrderPaid(changed);
            this.WakeUp();
        }
        else if (payment.Status is "partially_paid" or "failed" or "refunded")
        {
            this._telegram.PaymentProblem(changed);
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var waitingForLogout = false;
            try
            {
                await this.CheckInvoicesAsync(stoppingToken).ConfigureAwait(false);
                await this.CheckNowPaymentsAsync(stoppingToken).ConfigureAwait(false);
                waitingForLogout = await this.DeliverAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                this._logger.LogError(ex, "Donation processing failed.");
            }

            try
            {
                await this._wakeUp.WaitAsync(waitingForLogout ? LogoutInterval : Interval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static void SetPaid(DonationOrder order, string note)
    {
        order.Status = order.Coins > 0 ? OrderStatus.Delivered : OrderStatus.Paid;
        order.PaidUtc = DateTime.UtcNow;
        order.DeliveredUtc = order.Coins > 0 ? order.PaidUtc : null;
        order.Note = note;
        order.LastError = null;
    }

    private async Task CheckInvoicesAsync(CancellationToken cancellationToken)
    {
        if (!this._cryptoBot.IsConfigured)
        {
            return;
        }

        // Invoices expire after two hours; a little longer is asked, in case the site was down meanwhile.
        var since = DateTime.UtcNow - CryptoBotClient.InvoiceLifetime - TimeSpan.FromDays(1);
        var open = this._store.Find(o => o.Method == PaymentMethod.CryptoBot && o.Status == OrderStatus.Pending && o.InvoiceId is not null && o.CreatedUtc > since);
        foreach (var chunk in open.Chunk(100))
        {
            var invoices = await this._cryptoBot.GetInvoicesAsync(chunk.Select(o => o.InvoiceId!.Value).ToList(), cancellationToken).ConfigureAwait(false);
            foreach (var invoice in invoices ?? [])
            {
                var order = chunk.FirstOrDefault(o => o.InvoiceId == invoice.InvoiceId);
                if (order is null)
                {
                    continue;
                }

                if (invoice.Status == "paid" && MarkPaid(this._store, order.Id, "CryptoBot (checked)") is { } paid)
                {
                    this._logger.LogInformation("Order {Code} was paid through the CryptoBot.", order.Code);
                    this._telegram.OrderPaid(paid);
                }
                else if (invoice.Status == "expired")
                {
                    this._store.Update(order.Id, [OrderStatus.Pending], o => o.Status = OrderStatus.Expired);
                }
            }
        }
    }

    /// <summary>
    /// Asks NOWPayments again for the payments which its callbacks named, in case a later callback got lost,
    /// and lets orders expire whose invoice wasn't paid in time.
    /// </summary>
    private async Task CheckNowPaymentsAsync(CancellationToken cancellationToken)
    {
        var open = this._store.Find(o => o.Method == PaymentMethod.NowPayments && o.Status == OrderStatus.Pending);
        var expiredBefore = DateTime.UtcNow - NowPaymentsClient.PaymentLifetime;
        foreach (var order in open)
        {
            if (order.CreatedUtc < expiredBefore)
            {
                this._store.Update(order.Id, [OrderStatus.Pending], o => o.Status = OrderStatus.Expired);
                continue;
            }

            // Without a payment the donor hasn't chosen a currency yet; a partial payment waits for the admin.
            if (order.PaymentId is not { } paymentId || order.PaymentStatus == "partially_paid" || !this._nowPayments.IsConfigured)
            {
                continue;
            }

            if (await this._nowPayments.GetPaymentAsync(paymentId, cancellationToken).ConfigureAwait(false) is { } payment
                && payment.PaymentId == paymentId && payment.Status != order.PaymentStatus)
            {
                this.Apply(order, payment, "NOWPayments (checked)");
            }
        }
    }

    /// <returns>Whether an order waits for its player to log out.</returns>
    private async Task<bool> DeliverAsync(CancellationToken cancellationToken)
    {
        var paid = this._store.Find(o => o.Status == OrderStatus.Paid);
        if (paid.Count == 0)
        {
            return false;
        }

        var waitingForLogout = false;
        using var scope = this._scopes.CreateScope();
        var api = scope.ServiceProvider.GetRequiredService<GameServerApi>();
        foreach (var id in paid.OrderBy(o => o.PaidUtc).Select(o => o.Id))
        {
            // Read again: a name change before it may have renamed the character of this order.
            if (this._store.Get(id) is not { Status: OrderStatus.Paid } order)
            {
                continue;
            }

            var result = await api.GrantDonationRewardAsync(order, cancellationToken).ConfigureAwait(false);
            // An admin may have cancelled the order in this moment; what was given counts.
            this._store.Update(order.Id, result.Status == RewardStatus.Granted ? [OrderStatus.Paid, OrderStatus.Cancelled] : [OrderStatus.Paid], o =>
            {
                o.LastError = result.Error;
                switch (result.Status)
                {
                    case RewardStatus.Granted:
                        o.Status = OrderStatus.Delivered;
                        o.DeliveredUtc = DateTime.UtcNow;
                        // Mu Coins belong to the account which spent them, whoever has the character now.
                        o.LoginName ??= result.LoginName;
                        o.VipUntilUtc = result.VipUntil;
                        o.LegendUntilUtc = result.LegendUntil;
                        o.PveUntilUtc = result.PveUntil;
                        o.InventoryExtensions = result.InventoryExtensions;
                        o.NewClass = result.CharacterClass ?? o.NewClass;
                        break;
                    case RewardStatus.Uncertain:
                        o.Status = OrderStatus.Uncertain;
                        break;
                    case RewardStatus.Refused when o.Method == PaymentMethod.MuCoin:
                        // Nothing was given, so the Mu Coins go back and the player can choose again, without an admin.
                        o.Status = OrderStatus.Cancelled;
                        break;
                    case RewardStatus.Refused:
                        o.Status = OrderStatus.Failed;
                        break;
                }
            });

            if (result.Status == RewardStatus.Granted)
            {
                this._telegram.OrderDelivered(order, result);
                this.FollowNameChange(order);
            }
            else if (result.Status is RewardStatus.Refused or RewardStatus.Uncertain)
            {
                this._telegram.OrderProblem(order, result);
            }

            if (result.Status == RewardStatus.Granted && order.NewName is not null)
            {
                this._logger.LogInformation("Order {Code}: {Character} ({Login}) is called {NewName} now.", order.Code, order.Character, result.LoginName, order.NewName);
            }
            else if (result.Status == RewardStatus.Granted && order.NewClass is not null)
            {
                this._logger.LogInformation("Order {Code}: {Character} ({Login}) is a {NewClass} now.", order.Code, order.Character, result.LoginName, result.CharacterClass);
            }
            else if (result.Status == RewardStatus.Granted && order.Backpacks > 0)
            {
                this._logger.LogInformation("Order {Code}: {Count} Magic Backpacks given to {Character} ({Login}).", order.Code, order.Backpacks, order.Character, result.LoginName);
            }
            else if (result.Status == RewardStatus.Granted && order.VaultExpansion)
            {
                this._logger.LogInformation("Order {Code}: the vault of {Login} is extended now.", order.Code, result.LoginName);
            }
            else if (result.Status == RewardStatus.Granted && order.FarmReturn)
            {
                this._logger.LogInformation("Order {Code}: the farm return of {Login} is unlocked now.", order.Code, result.LoginName);
            }
            else if (result.Status == RewardStatus.Granted)
            {
                this._logger.LogInformation("Order {Code}: {Days} VIP days, {LegendDays} Legend days and {PveDays} days of the PvE buff given to {Login} ({Character}).", order.Code, order.VipDays, order.LegendDays, order.PveDays, result.LoginName, order.Character);
            }
            else if (result.Status is RewardStatus.Refused or RewardStatus.Uncertain)
            {
                this._logger.LogWarning("Order {Code} not delivered ({Status}): {Error}", order.Code, result.Status, result.Error);
            }
            else if (result.Status == RewardStatus.Online)
            {
                waitingForLogout = true;
            }
            else if (result.Status == RewardStatus.Unavailable)
            {
                // The others would fail the same way.
                break;
            }
        }

        return waitingForLogout;
    }

    /// <summary>Lets the other orders of a renamed character follow it, so their rewards still find it.</summary>
    /// <param name="renamed">The delivered order of the name change.</param>
    private void FollowNameChange(DonationOrder renamed)
    {
        if (renamed.NewName is not { } newName)
        {
            return;
        }

        OrderStatus[] open = [OrderStatus.Pending, OrderStatus.Paid, OrderStatus.Failed, OrderStatus.Uncertain, OrderStatus.Expired];
        foreach (var other in this._store.Find(o => o.Id != renamed.Id && o.Character == renamed.Character && open.Contains(o.Status)))
        {
            this._store.Update(other.Id, open, o => o.Character = newName);
        }
    }
}
