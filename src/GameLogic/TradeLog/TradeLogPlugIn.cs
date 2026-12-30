// <copyright file="TradeLogPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.TradeLog;

using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.GlobalMarket;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.PlugIns;
using Nito.AsyncEx;

/// <summary>
/// Writes every finished trade and every sale in a personal store or on the global market into a text file per day,
/// so that an administrator can check the complaint of a player.
/// </summary>
/// <remarks>
/// The entries have the format of the server log, so that the log page of the admin panel and its search
/// can handle them. They are in files of their own, because the server log contains far more and is kept shorter.
/// The day and the time are in the time zone of the server, like the times which the players see.
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.TradeLogPlugIn_Name), Description = nameof(PlugInResources.TradeLogPlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("70DF5FA1-283D-4693-884F-07A4BB674E6F")]
public sealed class TradeLogPlugIn : IPlayerDealPlugIn, IMarketSalePlugIn, ISupportCustomConfiguration<TradeLogConfiguration>, ISupportDefaultCustomConfiguration
{
    private const string FileNamePrefix = "trades-";
    private const string FileExtension = ".txt";

    /// <summary>
    /// The game servers of a process share this plugin, and therefore the files.
    /// </summary>
    private readonly AsyncLock _fileLock = new();

    /// <inheritdoc />
    public TradeLogConfiguration? Configuration { get; set; }

    /// <inheritdoc />
    public object CreateDefaultConfig() => new TradeLogConfiguration();

    /// <inheritdoc />
    public ValueTask DealFinishedAsync(PlayerDeal deal) => this.WriteAsync(deal.First.Player, time => DescribeDeal(deal, time));

    /// <inheritdoc />
    public ValueTask ItemSoldAsync(MarketSale sale) => this.WriteAsync(sale.Buyer, time => DescribeSale(sale, time));

    /// <summary>
    /// Describes a deal in one line, so that a search for a player or an item shows the whole deal.
    /// </summary>
    /// <param name="deal">The deal.</param>
    /// <param name="time">The time of the deal in the time zone of the server.</param>
    /// <returns>The line.</returns>
    internal static string DescribeDeal(PlayerDeal deal, DateTimeOffset time)
    {
        var player = deal.First.Player;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{time:yyyy-MM-dd HH:mm:ss.fff zzz} [{(deal.IsStoreSale ? "Store" : "Trade")}] {DescribeShare(deal.First)} | {DescribeShare(deal.Second)} | server {(player.GameContext as IGameServerContext)?.Id}, {player.CurrentMap?.Definition.Name} ({player.Position})");
    }

    /// <summary>
    /// Describes a sale on the global market in one line, in the same way.
    /// </summary>
    /// <param name="sale">The sale.</param>
    /// <param name="time">The time of the sale in the time zone of the server.</param>
    /// <returns>The line.</returns>
    internal static string DescribeSale(MarketSale sale, DateTimeOffset time)
    {
        var buyer = sale.Buyer;
        var price = sale.Price.Parts.Select(part => $"{part.Amount} x {part.Currency.GetName(buyer.GameContext.Configuration)}");
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{time:yyyy-MM-dd HH:mm:ss.fff zzz} [Market] {sale.Listing.SellerName} (account id {sale.Listing.AccountId}) gave {DescribeItem(sale.Item)} | {DescribePlayer(buyer)} gave {string.Join(", ", price)} | server {(buyer.GameContext as IGameServerContext)?.Id}, listing {sale.Listing.GetId()}");
    }

    /// <summary>
    /// Appends an entry to the file of the day, and deletes the files which are too old or exceed the maximum size.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="entry">The entry.</param>
    /// <returns><c>false</c>, if the file of the day alone has the maximum size, so that nothing was written.</returns>
    internal async ValueTask<bool> TryWriteAsync(DateOnly day, string entry)
    {
        var configuration = this.Configuration ??= new TradeLogConfiguration();
        var maximumSize = Math.Max(1, configuration.MaximumSizeInMegabytes) * 1024L * 1024L;

        using var l = await this._fileLock.LockAsync().ConfigureAwait(false);
        var directory = Directory.CreateDirectory(string.IsNullOrWhiteSpace(configuration.DirectoryPath) ? "logs" : configuration.DirectoryPath);
        var file = new FileInfo(Path.Combine(directory.FullName, GetFileName(day)));
        if (file.Exists && file.Length >= maximumSize)
        {
            return false;
        }

        await File.AppendAllTextAsync(file.FullName, entry + Environment.NewLine).ConfigureAwait(false);

        // The names contain the day, so their order is the order of the days.
        var oldestFileName = GetFileName(day.AddDays(-Math.Max(1, configuration.DaysToKeep)));
        foreach (var other in directory.GetFiles($"{FileNamePrefix}*{FileExtension}").OrderByDescending(f => f.Name, StringComparer.Ordinal))
        {
            maximumSize -= other.Length;
            if (other.Name != file.Name && (maximumSize < 0 || string.CompareOrdinal(other.Name, oldestFileName) < 0))
            {
                other.Delete();
            }
        }

        return true;
    }

    private static string GetFileName(DateOnly day) => FileNamePrefix + day.ToString("O", CultureInfo.InvariantCulture) + FileExtension;

    private static string DescribeShare(PlayerDealShare share)
    {
        var gifts = share.Items
            .GroupBy(DescribeItem)
            .Select(group => group.Count() > 1 ? $"{group.Count()} x {group.Key}" : group.Key)
            .ToList();
        if (share.Money > 0)
        {
            gifts.Add(string.Create(CultureInfo.InvariantCulture, $"{share.Money:N0} zen"));
        }

        if (share.Coins > 0)
        {
            gifts.Add(string.Create(CultureInfo.InvariantCulture, $"{share.Coins:N0} {share.CoinType}"));
        }

        return $"{DescribePlayer(share.Player)} gave {(gifts.Count > 0 ? string.Join(", ", gifts) : "nothing")}";
    }

    private static string DescribePlayer(Player player)
        => $"{player.Name} (account {player.Account?.LoginName}{(player is OfflinePlayer ? ", offline" : null)})";

    private static string DescribeItem(Item item)
    {
        // The text of an item begins with its slot, which says nothing about the deal.
        var text = item.ToString();
        text = text[(text.IndexOf(": ", StringComparison.Ordinal) + 2)..];
        if (item.IsWearable())
        {
            // With the id, the item can be found in the database later, wherever it is then.
            return $"{text} [{item.GetId()}]";
        }

        var isSingleJewel = item.IsStackableJewel() && item.GetPieces() == 1;
        return item.IsStackable() && !isSingleJewel ? string.Create(CultureInfo.InvariantCulture, $"{text} ({item.Durability:0} pieces)") : text;
    }

    private async ValueTask WriteAsync(Player player, Func<DateTimeOffset, string> describe)
    {
        var logger = player.Logger;
        string? entry = null;
        try
        {
            var time = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, player.GameContext.ServerTimeZone);
            entry = describe(time);
            if (!await this.TryWriteAsync(DateOnly.FromDateTime(time.DateTime), entry).ConfigureAwait(false))
            {
                logger.LogError("The trade log of this day reached its maximum size, so this entry isn't in it: {Entry}", entry);
            }
        }
        catch (Exception ex)
        {
            // The deal is already done, so a full disk must not turn it into an error for the players.
            logger.LogError(ex, "Couldn't write to the trade log: {Entry}", entry);
        }
    }
}
