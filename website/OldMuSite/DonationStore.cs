namespace OldMu.Site;

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

/// <summary>
/// Keeps the donation settings and orders in <c>donation-settings.json</c> and <c>donation-orders.json</c> of the data folder.
/// </summary>
/// <remarks>
/// All access goes through one lock; the files are small and written as a whole, through a temporary
/// file, so a crash never leaves half a file. Callers get copies, never the stored objects.
/// </remarks>
public sealed class DonationStore
{
    /// <summary>The characters of order codes, without the ones which are easy to confuse (0/O, 1/I).</summary>
    private const string CodeAlphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object _lock = new();
    private readonly string _settingsPath;
    private readonly string _ordersPath;
    private readonly ILogger<DonationStore> _logger;
    private DonationSettings _settings;
    private readonly List<DonationOrder> _orders;

    /// <summary>Initializes a new instance of the <see cref="DonationStore"/> class.</summary>
    /// <param name="options">The site options.</param>
    /// <param name="logger">The logger.</param>
    public DonationStore(IOptions<SiteOptions> options, ILogger<DonationStore> logger)
    {
        this._logger = logger;
        var directory = Path.GetFullPath(options.Value.DataDirectory);
        Directory.CreateDirectory(directory);
        this._settingsPath = Path.Combine(directory, "donation-settings.json");
        this._ordersPath = Path.Combine(directory, "donation-orders.json");
        this._settings = this.Load(this._settingsPath, DonationSettings.CreateDefault);
        this._orders = this.Load(this._ordersPath, () => new List<DonationOrder>());
    }

    /// <summary>Gets a copy of the settings.</summary>
    /// <returns>The settings.</returns>
    public DonationSettings GetSettings()
    {
        lock (this._lock)
        {
            return Clone(this._settings);
        }
    }

    /// <summary>Replaces the settings.</summary>
    /// <param name="settings">The new settings.</param>
    public void SaveSettings(DonationSettings settings)
    {
        lock (this._lock)
        {
            this._settings = Clone(settings);
            Save(this._settingsPath, this._settings);
        }
    }

    /// <summary>Adds a new order and gives it a unique id and code.</summary>
    /// <param name="order">The order, without id and code.</param>
    /// <returns>A copy of the stored order.</returns>
    public DonationOrder Add(DonationOrder order)
    {
        lock (this._lock)
        {
            var stored = Clone(order);
            stored.Id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
            do
            {
                stored.Code = "OM-" + RandomNumberGenerator.GetString(CodeAlphabet, 5);
            }
            while (this._orders.Any(o => o.Code == stored.Code));

            this._orders.Add(stored);
            Save(this._ordersPath, this._orders);
            return Clone(stored);
        }
    }

    /// <summary>Gets a copy of an order.</summary>
    /// <param name="id">The id of the order.</param>
    /// <returns>The order; <c>null</c> if it doesn't exist.</returns>
    public DonationOrder? Get(string id)
    {
        lock (this._lock)
        {
            return this._orders.FirstOrDefault(o => o.Id == id) is { } order ? Clone(order) : null;
        }
    }

    /// <summary>Gets copies of the orders which match, newest first.</summary>
    /// <param name="predicate">The filter.</param>
    /// <returns>The orders.</returns>
    public List<DonationOrder> Find(Func<DonationOrder, bool> predicate)
    {
        lock (this._lock)
        {
            return this._orders.Where(predicate).OrderByDescending(o => o.CreatedUtc).Select(Clone).ToList();
        }
    }

    /// <summary>Changes an order, if it still is in an expected state.</summary>
    /// <param name="id">The id of the order.</param>
    /// <param name="expected">The states in which the change is allowed.</param>
    /// <param name="change">The change.</param>
    /// <returns>A copy of the changed order; <c>null</c> if it doesn't exist or its state didn't match.</returns>
    public DonationOrder? Update(string id, IReadOnlyCollection<OrderStatus> expected, Action<DonationOrder> change)
    {
        lock (this._lock)
        {
            if (this._orders.FirstOrDefault(o => o.Id == id) is not { } order || !expected.Contains(order.Status))
            {
                return null;
            }

            change(order);
            Save(this._ordersPath, this._orders);
            return Clone(order);
        }
    }

    private static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions), JsonOptions)!;

    private static void Save<T>(string path, T value)
    {
        var temporary = path + ".tmp";
        File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions));
        File.Move(temporary, path, true);
    }

    private T Load<T>(string path, Func<T> create)
    {
        if (!File.Exists(path))
        {
            return create();
        }

        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), JsonOptions) ?? create();
        }
        catch (JsonException ex)
        {
            // Never start over silently: the orders are money. The broken file has to be fixed by hand.
            this._logger.LogCritical(ex, "{Path} can't be read.", path);
            throw;
        }
    }
}
