namespace OldMu.Site;

/// <summary>
/// Notices paid CryptoBot invoices and gives the rewards of paid orders through the game server API.
/// </summary>
/// <remarks>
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

    private readonly DonationStore _store;
    private readonly CryptoBotClient _cryptoBot;
    private readonly IServiceScopeFactory _scopes;
    private readonly TelegramNotifier _telegram;
    private readonly ILogger<DonationWorker> _logger;
    private readonly SemaphoreSlim _wakeUp = new(0);

    /// <summary>Initializes a new instance of the <see cref="DonationWorker"/> class.</summary>
    /// <param name="store">The order store.</param>
    /// <param name="cryptoBot">The CryptoBot client.</param>
    /// <param name="scopes">Creates the scopes for the game server API client.</param>
    /// <param name="telegram">Tells the admin about payments, rewards and problems.</param>
    /// <param name="logger">The logger.</param>
    public DonationWorker(DonationStore store, CryptoBotClient cryptoBot, IServiceScopeFactory scopes, TelegramNotifier telegram, ILogger<DonationWorker> logger)
    {
        this._store = store;
        this._cryptoBot = cryptoBot;
        this._scopes = scopes;
        this._telegram = telegram;
        this._logger = logger;
    }

    /// <summary>Marks an order as paid, if it waits for the payment.</summary>
    /// <param name="store">The order store.</param>
    /// <param name="id">The id of the order.</param>
    /// <param name="note">Who confirmed the payment.</param>
    /// <returns>The paid order; <c>null</c> if it didn't wait for a payment.</returns>
    public static DonationOrder? MarkPaid(DonationStore store, string id, string note)
        => store.Update(id, [OrderStatus.Pending, OrderStatus.Expired], order =>
        {
            order.Status = OrderStatus.Paid;
            order.PaidUtc = DateTime.UtcNow;
            order.Note = note;
            order.LastError = null;
        });

    /// <summary>Lets the worker run now instead of at its next interval.</summary>
    public void WakeUp()
    {
        if (this._wakeUp.CurrentCount == 0)
        {
            this._wakeUp.Release();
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
        foreach (var order in paid.OrderBy(o => o.PaidUtc))
        {
            var result = await api.GrantDonationRewardAsync(order, cancellationToken).ConfigureAwait(false);
            this._store.Update(order.Id, [OrderStatus.Paid], o =>
            {
                o.LastError = result.Error;
                switch (result.Status)
                {
                    case RewardStatus.Granted:
                        o.Status = OrderStatus.Delivered;
                        o.DeliveredUtc = DateTime.UtcNow;
                        o.LoginName = result.LoginName;
                        o.VipUntilUtc = result.VipUntil;
                        o.InventoryExtensions = result.InventoryExtensions;
                        break;
                    case RewardStatus.Uncertain:
                        o.Status = OrderStatus.Uncertain;
                        break;
                    case RewardStatus.Refused:
                        o.Status = OrderStatus.Failed;
                        break;
                }
            });

            if (result.Status == RewardStatus.Granted)
            {
                this._telegram.OrderDelivered(order, result);
            }
            else if (result.Status is RewardStatus.Refused or RewardStatus.Uncertain)
            {
                this._telegram.OrderProblem(order, result);
            }

            if (result.Status == RewardStatus.Granted && order.Backpacks > 0)
            {
                this._logger.LogInformation("Order {Code}: {Count} Magic Backpacks given to {Character} ({Login}).", order.Code, order.Backpacks, order.Character, result.LoginName);
            }
            else if (result.Status == RewardStatus.Granted)
            {
                this._logger.LogInformation("Order {Code}: {Days} VIP days given to {Login} ({Character}).", order.Code, order.VipDays, result.LoginName, order.Character);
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
}
