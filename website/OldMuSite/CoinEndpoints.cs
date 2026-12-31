namespace OldMu.Site;

using System.Security.Claims;
using System.Text.Json.Nodes;

/// <summary>
/// What happens with the Mu Coins of an account: players spend them on services (<c>/api/account/purchases</c>), and admins
/// look at the balances and correct them (<c>/api/admin/coins</c>). Buying Mu Coins is in <see cref="DonationEndpoints"/>.
/// </summary>
/// <remarks>
/// A purchase takes the Mu Coins at once, and the <see cref="DonationWorker"/> gives the service as soon as the account is
/// out of the game. If the game server refuses it, the Mu Coins go back by themselves.
/// </remarks>
public static class CoinEndpoints
{
    /// <summary>The Mu Coins which one package gives or costs at most, and one correction changes at most.</summary>
    public const int MaximumCoins = 1_000_000;

    /// <summary>Maps the endpoints.</summary>
    /// <param name="app">The application.</param>
    public static void MapCoinEndpoints(this WebApplication app)
    {
        app.MapPost("/api/account/purchases", PurchaseAsync)
            .RequireAuthorization(policy => policy.AddAuthenticationSchemes(PlayerEndpoints.Scheme).RequireAuthenticatedUser())
            .RequireRateLimiting("player");

        var admin = app.MapGroup("/api/admin/coins").RequireAuthorization();
        admin.MapGet(string.Empty, (string? search, DonationStore store) =>
        {
            var text = search?.Trim() ?? string.Empty;
            var accounts = store.GetCoinAccounts();
            return Results.Ok(new
            {
                total = accounts.Sum(a => a.Balance),
                accounts = accounts.Where(a => a.LoginName.Contains(text, StringComparison.OrdinalIgnoreCase)),
            });
        });

        admin.MapPost(string.Empty, async (CoinCorrectionRequest request, HttpContext context, DonationStore store, GameServerApi api, ILogger<DonationStore> logger) =>
        {
            var login = request.Login?.Trim() ?? string.Empty;
            var reason = request.Reason?.Trim() ?? string.Empty;
            if (request.Coins == 0 || Math.Abs((long)request.Coins) > MaximumCoins)
            {
                return Results.BadRequest(new { error = $"Enter how many Mu Coins to add, or with a minus to take away (up to {MaximumCoins})." });
            }

            if (reason.Length is 0 or > 200)
            {
                return Results.BadRequest(new { error = "Enter the reason (up to 200 characters)." });
            }

            // A typing mistake would give the Mu Coins to nobody, or to the first player who registers this login.
            var exists = Validation.LoginName().IsMatch(login) ? await api.AccountExistsAsync(login, context.RequestAborted).ConfigureAwait(false) : false;
            if (exists != true)
            {
                return exists is null
                    ? Results.Json(new { error = "The game server is not reachable right now. Please try again later." }, statusCode: StatusCodes.Status503ServiceUnavailable)
                    : Results.BadRequest(new { error = $"There is no account \"{login}\". Upper and lower case matter." });
            }

            var now = DateTime.UtcNow;
            var order = store.Add(new DonationOrder
            {
                PackageId = "correction",
                PackageName = "Correction",
                Coins = request.Coins,
                LoginName = login,
                Method = PaymentMethod.Correction,
                Currency = DonationOrder.CoinCurrency,
                Status = OrderStatus.Delivered,
                CreatedUtc = now,
                DeliveredUtc = now,
                Note = "admin: " + reason,
            });
            var balance = store.GetCoinBalance(login);
            logger.LogInformation("Correction {Code}: {Coins} Mu Coins for account {Login}, which has {Balance} now.", order.Code, request.Coins, login, balance);
            return Results.Ok(new { login, balance });
        });
    }

    /// <summary>Gets the services which players can pay with Mu Coins.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The services, as the pages show them.</returns>
    public static IEnumerable<object> GetServices(DonationSettings settings)
        => settings.Packages.Where(IsService).Select(p => new { p.Id, p.VipDays, p.LegendDays, p.PveDays, p.Backpacks, p.VaultExpansion, p.FarmReturn, p.NameChange, p.ClassChange, price = p.PriceCoins });

    private static bool IsService(DonationPackage package) => package is { Active: true, Coins: 0, PriceCoins: > 0 };

    private static async Task<IResult> PurchaseAsync(PurchaseRequest request, HttpContext context, DonationStore store, GameServerApi api, DonationWorker worker, ILogger<DonationStore> logger)
    {
        var settings = store.GetSettings();
        var login = context.User.Identity?.Name ?? string.Empty;
        if (settings.Packages.FirstOrDefault(p => IsService(p) && p.Id == request.Package) is not { } package)
        {
            return Results.BadRequest(new { error = "This isn't for sale anymore. Reload the page." });
        }

        if (package.PriceCoins != request.Price)
        {
            return Results.Conflict(new { error = "The price has changed. Reload the page." });
        }

        if (!Guid.TryParse(request.RequestId, out var requestId))
        {
            return Results.BadRequest(new { error = "Something went wrong. Please try again." });
        }

        // The page sends a purchase again when it got no answer; the first one may have gone through all the same.
        var purchaseId = requestId.ToString("N");
        if (store.Find(o => o.RequestId == purchaseId && o.LoginName == login).FirstOrDefault() is { } earlier)
        {
            return Bought(earlier);
        }

        var (result, account) = await api.GetOwnAccountAsync(login, context.User.FindFirstValue(PlayerEndpoints.StampClaim) ?? string.Empty, context.RequestAborted).ConfigureAwait(false);
        if (result != OwnAccountResult.Ok || account is null)
        {
            return await PlayerEndpoints.SessionOverOrProblemAsync(context, result).ConfigureAwait(false);
        }

        // VIP, Legend and the PvE buff are for the whole account; the game server finds it by any of its characters.
        var characters = (account["characters"] as JsonArray ?? []).Select(c => (Name: (string?)c?["name"], Class: (string?)c?["characterClass"])).Where(c => c.Name is not null).ToList();
        if (characters.Count == 0)
        {
            return Results.BadRequest(new { error = "Create a character in the game first." });
        }

        var forCharacter = package.Backpacks > 0 || package.NameChange || package.ClassChange;
        var (character, currentClass) = forCharacter ? characters.FirstOrDefault(c => c.Name == request.Character) : characters[0];
        if (character is null)
        {
            return Results.BadRequest(new { error = "This character isn't on your account.", field = "character" });
        }

        if (package.Backpacks > 0 && await CheckBackpacksAsync(package, character, store, api, context.RequestAborted).ConfigureAwait(false) is { } full)
        {
            return full;
        }

        if (package.VaultExpansion && CheckOnce(login, account, "isVaultExtended", "Your vault is already expanded.", o => o.VaultExpansion, store) is { } extended)
        {
            return extended;
        }

        if (package.FarmReturn && CheckOnce(login, account, "hasFarmReturn", "Your account has Farm Return already.", o => o.FarmReturn, store) is { } unlocked)
        {
            return unlocked;
        }

        var newName = package.NameChange ? request.NewName?.Trim() ?? string.Empty : null;
        if (newName is not null && await DonationEndpoints.CheckNewNameAsync(api, newName, character, context.RequestAborted).ConfigureAwait(false) is { } refusal)
        {
            return refusal;
        }

        var newClass = package.ClassChange ? request.NewClass ?? string.Empty : null;
        if (newClass is not null && (!CharacterClasses.IsFirstClass(newClass) || CharacterClasses.GetNumber(newClass) == CharacterClasses.GetNumber(currentClass)))
        {
            return Results.BadRequest(new { error = "Choose another class.", field = "newClass" });
        }

        var now = DateTime.UtcNow;
        var order = store.TryPurchase(new DonationOrder
        {
            Character = character,
            PackageId = package.Id,
            PackageName = package.Name,
            VipDays = package.VipDays,
            LegendDays = package.LegendDays,
            PveDays = package.PveDays,
            Backpacks = package.Backpacks,
            VaultExpansion = package.VaultExpansion,
            FarmReturn = package.FarmReturn,
            NewName = newName,
            NewClass = newClass,
            LoginName = login,
            Method = PaymentMethod.MuCoin,
            Amount = package.PriceCoins,
            Currency = DonationOrder.CoinCurrency,
            Status = OrderStatus.Paid,
            CreatedUtc = now,
            PaidUtc = now,
            RequestId = purchaseId,
            Ip = RegistrationLimiter.GetKey(context.Connection.RemoteIpAddress),
        });
        if (order is null)
        {
            return Results.BadRequest(new { error = "You don't have enough Mu Coins.", field = "coins" });
        }

        logger.LogInformation("Order {Code}: account {Login} bought {Package} for {Price} Mu Coins ({Character}).", order.Code, login, package.Id, package.PriceCoins, character);
        worker.WakeUp();
        return Bought(order);

        IResult Bought(DonationOrder purchase) => Results.Ok(new { order = DonationEndpoints.ToView(purchase, settings), coins = store.GetCoinBalance(login) });
    }

    /// <summary>Checks whether a character can take more Magic Backpacks, also counting the ones which it still waits for.</summary>
    /// <returns>The answer which refuses the purchase; <c>null</c> if it can.</returns>
    private static async Task<IResult?> CheckBackpacksAsync(DonationPackage package, string character, DonationStore store, GameServerApi api, CancellationToken cancellationToken)
    {
        var (answered, found) = await api.FindCharacterAsync(character, cancellationToken).ConfigureAwait(false);
        if (!answered || found is null)
        {
            return Results.Json(new { error = "The game server is not reachable right now. Please try again later." }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var free = found.FreeInventoryExtensions - store.Find(o => o.Status == OrderStatus.Paid && o.Character == character).Sum(o => o.Backpacks);
        return package.Backpacks <= free
            ? null
            : Results.BadRequest(new
            {
                error = free <= 0 ? "This character already has the largest inventory." : "This character can't take that many Magic Backpacks anymore.",
                field = "character",
            });
    }

    /// <summary>Checks whether an account can still get something which it needs only once, also counting an order which waits for the logout.</summary>
    /// <returns>The answer which refuses the purchase; <c>null</c> if it can.</returns>
    private static IResult? CheckOnce(string login, JsonNode account, string ownedField, string ownedError, Func<DonationOrder, bool> isSame, DonationStore store)
    {
        if ((bool?)account[ownedField] == true)
        {
            return Results.BadRequest(new { error = ownedError });
        }

        return store.Find(o => isSame(o) && o.LoginName == login && o.Status is OrderStatus.Paid or OrderStatus.Uncertain).Any()
            ? Results.BadRequest(new { error = "You have already bought this. You get it when your account is out of the game." })
            : null;
    }
}

/// <summary>A service which a player buys with Mu Coins.</summary>
/// <param name="Package">The package id.</param>
/// <param name="Price">The price which the page showed.</param>
/// <param name="Character">The character, for a Magic Backpack, a name change or a class change.</param>
/// <param name="NewName">The new name of the character, for a name change.</param>
/// <param name="NewClass">The new class of the character, for a class change.</param>
/// <param name="RequestId">A GUID which the page makes up for each purchase, see <see cref="DonationOrder.RequestId"/>.</param>
internal sealed record PurchaseRequest(string? Package, int Price, string? Character, string? NewName, string? NewClass, string? RequestId);

/// <summary>A change of the balance of an account by an admin.</summary>
/// <param name="Login">The exact login name.</param>
/// <param name="Coins">The Mu Coins to add, or below 0 to take away.</param>
/// <param name="Reason">Why.</param>
internal sealed record CoinCorrectionRequest(string? Login, int Coins, string? Reason);
