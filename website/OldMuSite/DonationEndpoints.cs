namespace OldMu.Site;

using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

/// <summary>
/// The endpoints of the donation page (<c>/api/donate/...</c>) and of its admin page (<c>/api/admin/...</c>).
/// </summary>
/// <remarks>
/// Money only buys Mu Coins: a signed in player chooses how many and a payment method. A bank transfer
/// gets a short code for its purpose, which an admin finds in the bank statement and confirms on the admin page; PayPal
/// and lava.top payments work the same way.
/// A CryptoBot or NOWPayments invoice is confirmed by the provider itself. With the confirmation, the Mu Coins are on the
/// balance of the account. What they are spent on is in <see cref="CoinEndpoints"/>.
/// </remarks>
public static partial class DonationEndpoints
{
    /// <summary>Orders which the admin page lists at most.</summary>
    private const int MaximumListedOrders = 500;

    /// <summary>The inventory extensions which a character can have, so the Magic Backpacks which one package can give at most.</summary>
    private const int MaximumBackpacks = 4;

    /// <summary>Maps the endpoints.</summary>
    /// <param name="app">The application.</param>
    public static void MapDonationEndpoints(this WebApplication app)
    {
        app.MapGet("/api/donate/options", async (HttpContext context, DonationStore store, CryptoBotClient cryptoBot, NowPaymentsClient nowPayments) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var settings = store.GetSettings();
            var methods = GetAvailableMethods(settings, cryptoBot, nowPayments);
            var login = await GetSignedInAsync(context).ConfigureAwait(false);
            return Results.Ok(new
            {
                account = login is null ? null : new { login, coins = store.GetCoinBalance(login) },
                methods = methods.Select(ToName),
                packages = settings.Packages.Where(p => p.Active && p.Coins > 0).Select(p => new
                {
                    p.Id,
                    p.Coins,
                    p.PriceUsd,
                    prices = methods.Where(m => IsOffered(settings, p, m)).ToDictionary(ToName, m => GetPrice(p, m).Amount),
                }),
                services = CoinEndpoints.GetServices(settings),
            });
        });

        app.MapPost("/api/donate/orders", async (OrderRequest request, HttpContext context, DonationStore store, CryptoBotClient cryptoBot, NowPaymentsClient nowPayments, TelegramNotifier telegram, IOptionsMonitor<SiteOptions> options, ILogger<DonationStore> logger) =>
        {
            if (await GetSignedInAsync(context).ConfigureAwait(false) is not { } login)
            {
                return Results.Json(new { error = "Sign in first: Mu Coins go to the balance of your account.", field = "signin" }, statusCode: StatusCodes.Status401Unauthorized);
            }

            var settings = store.GetSettings();
            if (settings.Packages.FirstOrDefault(p => p.Active && p.Coins > 0 && p.Id == request.Package) is not { } package)
            {
                return Results.BadRequest(new { error = "Choose a package.", field = "package" });
            }

            if (!Enum.TryParse<PaymentMethod>(request.Method, true, out var method) || !GetAvailableMethods(settings, cryptoBot, nowPayments).Contains(method))
            {
                return Results.BadRequest(new { error = "Choose a payment method.", field = "method" });
            }

            if (!IsOffered(settings, package, method))
            {
                return Results.BadRequest(new { error = "This package can't be paid this way. Choose another payment method.", field = "package" });
            }

            var (amount, currency) = GetPrice(package, method);
            var order = store.Add(new DonationOrder
            {
                PackageId = package.Id,
                PackageName = package.Name,
                Coins = package.Coins,
                LoginName = login,
                Method = method,
                Amount = amount,
                Currency = currency,
                Status = OrderStatus.Pending,
                CreatedUtc = DateTime.UtcNow,
                Ip = RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
            });

            if (method == PaymentMethod.CryptoBot)
            {
                var publicUrl = options.CurrentValue.PublicUrl.TrimEnd('/');
                var returnUrl = publicUrl.Length > 0 ? $"{publicUrl}/donate?order={order.Id}" : null;
                var invoice = await cryptoBot.CreateInvoiceAsync(amount, settings.CryptoBot.Assets, $"Old MU – {package.Coins} Mu Coin for {login} ({order.Code})", order.Id, returnUrl, context.RequestAborted).ConfigureAwait(false);
                if (invoice is null)
                {
                    store.Update(order.Id, [OrderStatus.Pending], o =>
                    {
                        o.Status = OrderStatus.Cancelled;
                        o.LastError = "The CryptoBot invoice couldn't be created.";
                    });
                    return Results.Json(new { error = "The crypto payment is not available right now. Please try again later." }, statusCode: StatusCodes.Status503ServiceUnavailable);
                }

                order = store.Update(order.Id, [OrderStatus.Pending], o =>
                {
                    o.InvoiceId = invoice.InvoiceId;
                    o.PayUrl = invoice.PayUrl;
                }) ?? order;
            }
            else if (method == PaymentMethod.NowPayments)
            {
                var returnUrl = $"{options.CurrentValue.PublicUrl.TrimEnd('/')}/donate?order={order.Id}";
                var invoice = await nowPayments.CreateInvoiceAsync(amount, order.Code, AsciiOnly($"Old MU - {package.Coins} Mu Coin for {login}"), returnUrl, context.RequestAborted).ConfigureAwait(false);
                if (invoice is null)
                {
                    store.Update(order.Id, [OrderStatus.Pending], o =>
                    {
                        o.Status = OrderStatus.Cancelled;
                        o.LastError = "The NOWPayments invoice couldn't be created.";
                    });
                    return Results.Json(new { error = "The crypto payment is not available right now. Please try again later." }, statusCode: StatusCodes.Status503ServiceUnavailable);
                }

                order = store.Update(order.Id, [OrderStatus.Pending], o =>
                {
                    o.InvoiceId = invoice.InvoiceId;
                    o.PayUrl = invoice.InvoiceUrl;
                }) ?? order;
            }

            logger.LogInformation("Donation order {Code}: {Coins} Mu Coins for account {Login} by {Method}.", order.Code, package.Coins, login, method);
            telegram.OrderCreated(order);
            return Results.Ok(ToView(order, settings));
        }).RequireRateLimiting("donate");

        app.MapGet("/api/donate/orders/{id}", (string id, DonationStore store) =>
            store.Get(id) is { } order ? Results.Ok(ToView(order, store.GetSettings())) : Results.NotFound(new { error = "The order doesn't exist." }));

        // Only for orders from before the Mu Coins, which were paid with money: somebody else may have taken the name between
        // the order and the payment; then the donor chooses another one. With Mu Coins, they go back instead.
        app.MapPost("/api/donate/orders/{id}/name", async (string id, NewNameRequest request, HttpContext context, DonationStore store, GameServerApi api, DonationWorker worker, ILogger<DonationStore> logger) =>
        {
            if (store.Get(id) is not { } order || !NeedsAnotherName(order))
            {
                return Results.Conflict(new { error = "The name of this order can't be changed anymore. Reload the page." });
            }

            var newName = request.NewName?.Trim() ?? string.Empty;
            if (await CheckNewNameAsync(api, newName, order.Character, context.RequestAborted).ConfigureAwait(false) is { } problem)
            {
                return problem;
            }

            var changed = store.Update(id, [OrderStatus.Failed], o =>
            {
                o.Note = $"donor: {newName} instead of {o.NewName} at {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC";
                o.NewName = newName;
                o.Status = OrderStatus.Paid;
                o.LastError = null;
            });
            if (changed is null)
            {
                return Results.Conflict(new { error = "The name of this order can't be changed anymore. Reload the page." });
            }

            logger.LogInformation("Order {Code}: the donor chose the name {NewName}.", changed.Code, newName);
            worker.WakeUp();
            return Results.Ok(ToView(changed, store.GetSettings()));
        }).RequireRateLimiting("donate");

        app.MapPost("/api/donate/cryptobot", async (HttpContext context, DonationStore store, CryptoBotClient cryptoBot, DonationWorker worker, TelegramNotifier telegram, ILogger<CryptoBotClient> logger) =>
        {
            using var buffer = new MemoryStream();
            await context.Request.Body.CopyToAsync(buffer, context.RequestAborted).ConfigureAwait(false);
            var body = buffer.ToArray();
            if (!cryptoBot.IsValidSignature(body, context.Request.Headers["crypto-pay-api-signature"]))
            {
                logger.LogWarning("CryptoBot webhook with an invalid signature from {Ip}.", context.Connection.RemoteIpAddress);
                return Results.Unauthorized();
            }

            var update = JsonNode.Parse(body);
            if ((string?)update?["update_type"] == "invoice_paid" && update["payload"] is JsonObject invoiceObject)
            {
                var invoice = CryptoBotClient.Parse(invoiceObject);
                if (invoice.Payload is { } orderId && store.Get(orderId) is { } order && order.Method == PaymentMethod.CryptoBot && order.InvoiceId == invoice.InvoiceId
                    && DonationWorker.MarkPaid(store, order.Id, "CryptoBot") is { } paid)
                {
                    logger.LogInformation("Order {Code} was paid through the CryptoBot.", order.Code);
                    telegram.OrderPaid(paid);
                    worker.WakeUp();
                }
            }

            return Results.Ok();
        });

        app.MapPost(NowPaymentsClient.CallbackPath, async (HttpContext context, DonationStore store, NowPaymentsClient nowPayments, DonationWorker worker, ILogger<NowPaymentsClient> logger) =>
        {
            using var buffer = new MemoryStream();
            await context.Request.Body.CopyToAsync(buffer, context.RequestAborted).ConfigureAwait(false);
            var body = buffer.ToArray();
            if (!nowPayments.IsValidSignature(body, context.Request.Headers["x-nowpayments-sig"]))
            {
                logger.LogWarning("NOWPayments callback with an invalid signature from {Ip}.", context.Connection.RemoteIpAddress);
                return Results.Unauthorized();
            }

            // Callbacks of payouts and the like have no payment id; they don't concern donations. A repeated
            // deposit to the address of a payment may name only the payment it follows.
            if (JsonNode.Parse(body) is JsonObject paymentObject && NowPaymentsClient.Parse(paymentObject) is { PaymentId: > 0 } payment)
            {
                var order = store.Find(o => o.Method == PaymentMethod.NowPayments
                    && ((payment.InvoiceId is { } invoiceId && o.InvoiceId == invoiceId)
                        || (payment.OrderId is { } code && o.Code == code)
                        || (payment.ParentPaymentId is { } parentId && o.PaymentId == parentId))).FirstOrDefault();
                if (order is null)
                {
                    logger.LogWarning("NOWPayments callback for payment {Payment} (invoice {Invoice}, order {OrderId}), which belongs to no order.", payment.PaymentId, payment.InvoiceId, payment.OrderId);
                }
                else
                {
                    worker.Apply(order, payment, "NOWPayments");
                }
            }

            return Results.Ok();
        });

        MapAdminEndpoints(app);
    }

    /// <summary>
    /// Gets the login name of the signed in player. The game server isn't asked, so Mu Coins can also be bought while it's
    /// down; spending them asks it whether the session is still valid.
    /// </summary>
    /// <returns>The login name; <c>null</c> if nobody is signed in.</returns>
    private static async Task<string?> GetSignedInAsync(HttpContext context)
        => (await context.AuthenticateAsync(PlayerEndpoints.Scheme).ConfigureAwait(false)).Principal?.Identity?.Name is { Length: > 0 } login ? login : null;

    /// <summary>Checks a new name for a character.</summary>
    /// <param name="api">The game server.</param>
    /// <param name="newName">The new name.</param>
    /// <param name="character">The current name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer which refuses the name; <c>null</c> if the character can get it.</returns>
    internal static async Task<IResult?> CheckNewNameAsync(GameServerApi api, string newName, string character, CancellationToken cancellationToken)
    {
        if (!CharacterName().IsMatch(newName))
        {
            return Refuse("The name must have 3 to 10 letters (a-z) or digits.");
        }

        if (newName == character)
        {
            return Refuse("The character already has this name.");
        }

        return await api.CheckNewNameAsync(newName, character, cancellationToken).ConfigureAwait(false) switch
        {
            (false, _, _) => Results.Json(new { error = "The game server is not reachable right now. Please try again later." }, statusCode: StatusCodes.Status503ServiceUnavailable),
            (_, false, _) => Refuse("The game server doesn't allow this name. Choose another one."),
            (_, _, false) => Refuse("This name is already taken. Choose another one."),
            _ => null,
        };

        static IResult Refuse(string error) => Results.BadRequest(new { error, field = "newName" });
    }

    /// <summary>Gets a value indicating whether a paid name change waits for another name, because the server refused the first one.</summary>
    private static bool NeedsAnotherName(DonationOrder order)
        => order is { Status: OrderStatus.Failed, NewName: not null } && order.LastError?.Contains("new name", StringComparison.OrdinalIgnoreCase) == true;

    private static void MapAdminEndpoints(WebApplication app)
    {
        app.MapPost("/api/admin/login", async (LoginRequest request, HttpContext context, IOptionsMonitor<SiteOptions> options, ILogger<DonationStore> logger) =>
        {
            var password = options.CurrentValue.AdminPassword;
            if (string.IsNullOrEmpty(password))
            {
                return Results.Json(new { error = "The admin page is switched off: Site__AdminPassword is not set." }, statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var expected = SHA256.HashData(Encoding.UTF8.GetBytes(password));
            var given = SHA256.HashData(Encoding.UTF8.GetBytes(request.Password ?? string.Empty));
            if (!CryptographicOperations.FixedTimeEquals(expected, given))
            {
                logger.LogWarning("Failed admin login from {Ip}.", context.Connection.RemoteIpAddress);
                return Results.Json(new { error = "Wrong password." }, statusCode: StatusCodes.Status401Unauthorized);
            }

            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "admin")], CookieAuthenticationDefaults.AuthenticationScheme);
            await context.SignInAsync(new ClaimsPrincipal(identity)).ConfigureAwait(false);
            logger.LogInformation("Admin login from {Ip}.", context.Connection.RemoteIpAddress);
            return Results.Ok();
        }).RequireRateLimiting("admin-login");

        var admin = app.MapGroup("/api/admin").RequireAuthorization();
        admin.MapPost("/logout", async (HttpContext context) =>
        {
            await context.SignOutAsync().ConfigureAwait(false);
            return Results.Ok();
        });

        admin.MapGet("/orders", (string? status, string? search, DonationStore store) =>
        {
            var statusFilter = Enum.TryParse<OrderStatus>(status, true, out var parsed) ? parsed : (OrderStatus?)null;
            var text = search?.Trim() ?? string.Empty;
            var orders = store.Find(o => (statusFilter is null || o.Status == statusFilter)
                && (text.Length == 0
                    || o.Code.Contains(text, StringComparison.OrdinalIgnoreCase)
                    || o.Character.Contains(text, StringComparison.OrdinalIgnoreCase)
                    || (o.LoginName?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false)));
            return Results.Ok(new
            {
                total = orders.Count,
                waiting = store.Find(o => o.Status == OrderStatus.Pending && (o.Method is PaymentMethod.Bog or PaymentMethod.PayPal or PaymentMethod.LavaTop)).Count,
                problems = store.Find(o => o.Status is OrderStatus.Failed or OrderStatus.Uncertain).Count,
                orders = orders.Take(MaximumListedOrders),
            });
        });

        admin.MapPost("/orders/{id}/{action}", (string id, string action, DonationStore store, DonationWorker worker) =>
        {
            var note = $"admin: {action} at {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC";
            var changed = action switch
            {
                "confirm" => DonationWorker.MarkPaid(store, id, note),
                "retry" => store.Update(id, [OrderStatus.Failed, OrderStatus.Uncertain], o =>
                {
                    o.Status = OrderStatus.Paid;
                    o.Note = note;
                }),
                "delivered" => store.Update(id, [OrderStatus.Uncertain], o =>
                {
                    o.Status = OrderStatus.Delivered;
                    o.DeliveredUtc = DateTime.UtcNow;
                    o.Note = note;
                }),
                "cancel" => store.Update(id, [OrderStatus.Pending, OrderStatus.Paid, OrderStatus.Failed, OrderStatus.Expired], o =>
                {
                    o.Status = OrderStatus.Cancelled;
                    o.Note = note;
                }),
                _ => null,
            };

            if (changed is null)
            {
                return Results.Conflict(new { error = "The order doesn't exist or its state doesn't allow this anymore. Reload the list." });
            }

            if (changed.Status == OrderStatus.Paid)
            {
                worker.WakeUp();
            }

            return Results.Ok(changed);
        });

        admin.MapGet("/settings", (DonationStore store, CryptoBotClient cryptoBot, NowPaymentsClient nowPayments, IOptionsMonitor<SiteOptions> options) =>
            Results.Ok(new
            {
                settings = store.GetSettings(),
                cryptoBotConfigured = cryptoBot.IsConfigured,
                cryptoBotTestnet = options.CurrentValue.CryptoBotTestnet,
                nowPaymentsMissing = nowPayments.GetMissingSettings(),
                nowPaymentsApiUrl = options.CurrentValue.NowPaymentsApiUrl,
            }));

        admin.MapPut("/settings", (DonationSettings settings, DonationStore store) =>
        {
            if (Validate(settings) is { } error)
            {
                return Results.BadRequest(new { error });
            }

            store.SaveSettings(settings);
            return Results.Ok(store.GetSettings());
        });
    }

    private static string? Validate(DonationSettings settings)
    {
        settings.Packages ??= [];
        settings.Bog ??= new();
        settings.CryptoBot ??= new();
        settings.NowPayments ??= new();
        settings.PayPal ??= new();
        settings.LavaTop ??= new();
        foreach (var package in settings.Packages)
        {
            package.Id = package.Id?.Trim() ?? string.Empty;
            package.Name = package.Name?.Trim() ?? string.Empty;
            if (!PackageId().IsMatch(package.Id))
            {
                return $"The id \"{package.Id}\" must have 1-20 small letters, digits or dashes.";
            }

            if (package.Name.Length is 0 or > 60)
            {
                return $"Package {package.Id}: the name must have 1-60 characters.";
            }

            bool[] kinds = [package.Coins > 0, package.VipDays + package.LegendDays + package.PveDays > 0, package.Backpacks > 0, package.VaultExpansion, package.FarmReturn, package.NameChange, package.ClassChange];
            if (package.VipDays is < 0 or > 3650 || package.LegendDays is < 0 or > 3650 || package.PveDays is < 0 or > 3650 || (package.LegendDays > 0 && package.PveDays > 0) || package.Backpacks is < 0 or > MaximumBackpacks
                || package.Coins is < 0 or > CoinEndpoints.MaximumCoins || package.PriceCoins is < 0 or > CoinEndpoints.MaximumCoins
                || kinds.Count(isGiven => isGiven) != 1)
            {
                return $"Package {package.Id}: give either Mu Coins (1-{CoinEndpoints.MaximumCoins}), or VIP days (1-3650), also together with either Legend or PvE buff days, or one of these alone, or Magic Backpacks (1-{MaximumBackpacks}), or a vault expansion, or the farm return, or a name change, or a class change, not more than one of them.";
            }

            if (package.PriceGel < 0 || package.PriceUsd < 0 || package.PriceRub < 0)
            {
                return $"Package {package.Id}: a price must not be negative.";
            }

            // Without a price, somebody would get it for nothing.
            if (package.Active && (package.Coins > 0 ? package.PriceGel == 0 || package.PriceUsd == 0 : package.PriceCoins == 0))
            {
                return package.Coins > 0
                    ? $"Package {package.Id}: enter the prices in GEL and USD, or switch it off."
                    : $"Package {package.Id}: enter the price in Mu Coins, or switch it off.";
            }
        }

        if (settings.Packages.GroupBy(p => p.Id).FirstOrDefault(g => g.Count() > 1) is { } duplicate)
        {
            return $"The id \"{duplicate.Key}\" is used twice.";
        }

        var account = settings.Bog;
        account.Iban = (account.Iban ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        account.Holder = account.Holder?.Trim() ?? string.Empty;
        account.Bic = account.Bic?.Trim().ToUpperInvariant() ?? string.Empty;
        account.Bank = account.Bank?.Trim() ?? string.Empty;
        if (account.Iban.Length > 0 && !Iban().IsMatch(account.Iban))
        {
            return $"\"{account.Iban}\" is not an IBAN.";
        }

        if (settings.NowPayments.MinimumUsd is < 0 or > 10000)
        {
            return "The NOWPayments minimum must be between 0 and 10000 USD.";
        }

        var payPal = settings.PayPal;
        payPal.Email = payPal.Email?.Trim() ?? string.Empty;
        if (payPal.Email.Length > 0 && !Email().IsMatch(payPal.Email))
        {
            return $"PayPal: \"{payPal.Email}\" is not an e-mail address.";
        }

        // The admin can paste the whole link; only its name is kept.
        payPal.MeName = PayPalMePrefix().Replace(payPal.MeName?.Trim() ?? string.Empty, string.Empty).TrimEnd('/');
        if (payPal.MeName.Length > 0 && !PayPalMeName().IsMatch(payPal.MeName))
        {
            return $"PayPal: \"{payPal.MeName}\" is not the name of a PayPal.Me link (letters and digits only).";
        }

        if (payPal.Enabled && payPal.Email.Length == 0 && payPal.MeName.Length == 0)
        {
            return "PayPal: enter the PayPal.Me link or the e-mail address, or switch it off.";
        }

        // Only a page of lava.top itself, so that a wrong paste never sends the donors to another site.
        var lavaTop = settings.LavaTop;
        lavaTop.Url = lavaTop.Url?.Trim() ?? string.Empty;
        if (lavaTop.Url.Length > 0 && !IsLavaTopUrl(lavaTop.Url))
        {
            return $"lava.top: \"{lavaTop.Url}\" is not a link to lava.top (https://lava.top/...).";
        }

        if (lavaTop.Enabled && lavaTop.Url.Length == 0)
        {
            return "lava.top: enter the link to your page, or switch it off.";
        }

        if (lavaTop.Enabled && !settings.Packages.Any(p => p.Active && p.Coins > 0 && p.PriceRub > 0))
        {
            return "lava.top: enter the price in RUB of at least one Mu Coin package, or switch it off.";
        }

        settings.CryptoBot.Assets = string.Join(',', (settings.CryptoBot.Assets ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(a => a.ToUpperInvariant()));
        return null;
    }

    /// <summary>Gets the methods which are switched on and complete, in the order in which the page shows them.</summary>
    private static List<PaymentMethod> GetAvailableMethods(DonationSettings settings, CryptoBotClient cryptoBot, NowPaymentsClient nowPayments)
    {
        var methods = new List<PaymentMethod>();
        if (settings.CryptoBot.Enabled && cryptoBot.IsConfigured && settings.CryptoBot.Assets.Length > 0)
        {
            methods.Add(PaymentMethod.CryptoBot);
        }

        if (settings.NowPayments.Enabled && nowPayments.IsConfigured
            && settings.Packages.Any(p => p.Active && p.Coins > 0 && IsOffered(settings, p, PaymentMethod.NowPayments)))
        {
            methods.Add(PaymentMethod.NowPayments);
        }

        if (settings.Bog.Enabled && settings.Bog.Iban.Length > 0 && settings.Bog.Holder.Length > 0)
        {
            methods.Add(PaymentMethod.Bog);
        }

        if (settings.PayPal.Enabled && (settings.PayPal.MeName.Length > 0 || settings.PayPal.Email.Length > 0))
        {
            methods.Add(PaymentMethod.PayPal);
        }

        if (settings.LavaTop.Enabled && IsLavaTopUrl(settings.LavaTop.Url)
            && settings.Packages.Any(p => p.Active && p.Coins > 0 && IsOffered(settings, p, PaymentMethod.LavaTop)))
        {
            methods.Add(PaymentMethod.LavaTop);
        }

        return methods;
    }

    /// <summary>
    /// Gets a value indicating whether a package can be paid with a method: NOWPayments refuses payments below its
    /// minimum amount, so it isn't offered for the packages which are cheaper than the minimum of the settings.
    /// lava.top is only offered for the packages which have a price in RUB.
    /// </summary>
    private static bool IsOffered(DonationSettings settings, DonationPackage package, PaymentMethod method) => method switch
    {
        PaymentMethod.NowPayments => package.PriceUsd >= settings.NowPayments.MinimumUsd,
        PaymentMethod.LavaTop => package.PriceRub > 0,
        _ => true,
    };

    /// <summary>Gets a value indicating whether a text is a link to a page of lava.top.</summary>
    private static bool IsLavaTopUrl(string text)
        => Uri.TryCreate(text, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps && url.UserInfo.Length == 0
            && (url.Host == "lava.top" || url.Host.EndsWith(".lava.top", StringComparison.Ordinal));

    private static (decimal Amount, string Currency) GetPrice(DonationPackage package, PaymentMethod method) => method switch
    {
        PaymentMethod.Bog => (package.PriceGel, "GEL"),
        PaymentMethod.LavaTop => (package.PriceRub, "RUB"),
        _ => (package.PriceUsd, "USD"),
    };

    /// <summary>Gets the name of a payment method for the pages.</summary>
    /// <param name="method">The method.</param>
    /// <returns>The name.</returns>
    internal static string ToName(PaymentMethod method) => method switch
    {
        PaymentMethod.Bog => "bog",
        PaymentMethod.NowPayments => "nowPayments",
        PaymentMethod.PayPal => "payPal",
        PaymentMethod.LavaTop => "lavaTop",
        PaymentMethod.MuCoin => "muCoin",
        PaymentMethod.Correction => "correction",
        _ => "cryptoBot",
    };

    /// <summary>Keeps the printable ASCII characters of a text, e.g. for the invoice description, whose callback NOWPayments signs.</summary>
    private static string AsciiOnly(string text) => new(text.Where(c => c is >= ' ' and <= '~').ToArray());

    /// <summary>Creates what the donor sees of an order: the payment details, but nothing of the admin side.</summary>
    /// <param name="order">The order.</param>
    /// <param name="settings">The settings with the accounts to pay to.</param>
    /// <returns>The view.</returns>
    internal static object ToView(DonationOrder order, DonationSettings settings)
    {
        var account = order.Method == PaymentMethod.Bog ? settings.Bog : null;
        var payPal = order.Method == PaymentMethod.PayPal && order.Status == OrderStatus.Pending ? settings.PayPal : null;

        return new
        {
            order.Id,
            order.Code,
            order.Character,
            account = order.Coins != 0 ? order.LoginName : null,
            package = order.PackageName,
            order.Coins,
            order.VipDays,
            order.LegendDays,
            order.PveDays,
            order.Backpacks,
            order.VaultExpansion,
            order.FarmReturn,
            order.NewName,
            order.NewClass,
            needsAnotherName = NeedsAnotherName(order),
            nameTaken = WasRefused("new name"),
            wearsEquipment = WasRefused("wears equipment"),
            method = ToName(order.Method),
            order.Amount,
            order.Currency,
            status = order.Status.ToString().ToLowerInvariant(),
            order.CreatedUtc,
            order.DeliveredUtc,
            order.VipUntilUtc,
            order.LegendUntilUtc,
            order.PveUntilUtc,
            order.InventoryExtensions,
            payUrl = order.Status == OrderStatus.Pending ? order.PayUrl : null,
            order.PaymentStatus,
            waitingForLogout = order.Status == OrderStatus.Paid && order.LastError?.Contains("online", StringComparison.OrdinalIgnoreCase) == true,
            bank = account is null ? null : new { account.Holder, account.Iban, account.Bic, account.Bank },
            payPal = payPal is null ? null : new { payPal.Email, Url = GetPayPalUrl(payPal, order) },
            lavaTop = order.Method == PaymentMethod.LavaTop && order.Status == OrderStatus.Pending ? new { settings.LavaTop.Url } : null,
        };

        // The game server tells the reason only as a text.
        bool WasRefused(string reason) => order is { Method: PaymentMethod.MuCoin, Status: OrderStatus.Cancelled, LastError: { } error } && error.Contains(reason, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Gets the PayPal.Me link with the amount filled in; <c>null</c> if the account has none.</summary>
    private static string? GetPayPalUrl(PayPalSettings settings, DonationOrder order)
        => settings.MeName.Length == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"https://www.paypal.com/paypalme/{settings.MeName}/{order.Amount:0.##}{order.Currency}");

    /// <summary>The character names which the server allows (its default <c>CharacterNameRegex</c>).</summary>
    [GeneratedRegex("^[A-Za-z0-9]{3,10}$")]
    private static partial Regex CharacterName();

    [GeneratedRegex("^[a-z0-9-]{1,20}$")]
    private static partial Regex PackageId();

    [GeneratedRegex("^[A-Z]{2}[0-9]{2}[A-Z0-9]{10,30}$")]
    private static partial Regex Iban();

    [GeneratedRegex(@"^[^@\s]{1,64}@[^@\s]+\.[^@\s]{2,}$")]
    private static partial Regex Email();

    [GeneratedRegex(@"^(https?://)?(www\.)?paypal\.(me|com/paypalme)/", RegexOptions.IgnoreCase)]
    private static partial Regex PayPalMePrefix();

    [GeneratedRegex("^[A-Za-z0-9]{1,20}$")]
    private static partial Regex PayPalMeName();
}

/// <summary>An order for Mu Coins.</summary>
/// <param name="Package">The package id.</param>
/// <param name="Method">The payment method: <c>bog</c>, <c>cryptoBot</c>, <c>nowPayments</c>, <c>payPal</c> or <c>lavaTop</c>.</param>
internal sealed record OrderRequest(string? Package, string? Method);

/// <summary>Another name for a paid name change.</summary>
/// <param name="NewName">The new name of the character.</param>
internal sealed record NewNameRequest(string? NewName);

/// <summary>The login of the admin page.</summary>
/// <param name="Password">The password.</param>
internal sealed record LoginRequest(string? Password);
