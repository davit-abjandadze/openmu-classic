// <copyright file="MarketPrice.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

using System.Globalization;

/// <summary>
/// The price of an item on the global market: amounts of one or more currencies, which all have to be paid.
/// </summary>
public sealed class MarketPrice
{
    private const char PartSeparator = ';';
    private const char AmountSeparator = ':';

    private MarketPrice(IReadOnlyList<(MarketCurrency Currency, int Amount)> parts)
    {
        this.Parts = parts;
    }

    /// <summary>
    /// Gets the amounts, in the order of <see cref="MarketCurrency.All"/>.
    /// </summary>
    public IReadOnlyList<(MarketCurrency Currency, int Amount)> Parts { get; }

    /// <summary>
    /// Creates a price.
    /// </summary>
    /// <param name="amounts">The amounts by the keys of the currencies. Currencies with an amount of 0 are left out.</param>
    /// <param name="maximumAmount">The maximum amount of each currency.</param>
    /// <returns>The price; <c>null</c>, if it isn't valid.</returns>
    public static MarketPrice? TryCreate(IReadOnlyDictionary<string, int> amounts, int maximumAmount)
    {
        if (amounts.Any(amount => amount.Value < 0 || amount.Value > maximumAmount || MarketCurrency.All.All(currency => currency.Key != amount.Key)))
        {
            return null;
        }

        var parts = MarketCurrency.All
            .Select(currency => (Currency: currency, Amount: amounts.GetValueOrDefault(currency.Key)))
            .Where(part => part.Amount > 0)
            .ToList();
        return parts.Count > 0 ? new MarketPrice(parts) : null;
    }

    /// <summary>
    /// Reads a price from its text.
    /// </summary>
    /// <param name="text">The text which <see cref="ToString"/> created.</param>
    /// <returns>The price; <c>null</c>, if the text isn't valid.</returns>
    public static MarketPrice? TryParse(string text)
    {
        var amounts = new Dictionary<string, int>();
        foreach (var part in text.Split(PartSeparator))
        {
            var separator = part.IndexOf(AmountSeparator);
            if (separator < 0
                || !int.TryParse(part.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
                || !amounts.TryAdd(part[..separator], amount))
            {
                return null;
            }
        }

        return TryCreate(amounts, int.MaxValue);
    }

    /// <inheritdoc />
    public override string ToString()
        => string.Join(PartSeparator, this.Parts.Select(part => string.Create(CultureInfo.InvariantCulture, $"{part.Currency.Key}{AmountSeparator}{part.Amount}")));
}
