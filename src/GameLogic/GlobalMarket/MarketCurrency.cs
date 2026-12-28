// <copyright file="MarketCurrency.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

using System.Globalization;
using MUnique.OpenMU.DataModel.Configuration;

/// <summary>
/// A kind of item with which prices on the global market are paid.
/// </summary>
/// <param name="Group">The group of the item.</param>
/// <param name="Number">The number of the item.</param>
/// <param name="Level">The level of the item.</param>
public sealed record MarketCurrency(byte Group, short Number, byte Level)
{
    /// <summary>
    /// The number of the Box of Luck, whose levels are the Silver Medal and the Boxes of Kundun.
    /// </summary>
    private const short BoxOfLuck = DataModel.ItemExtensions.SilverMedalNumber;

    /// <summary>
    /// Gets all currencies, in the order in which they're shown.
    /// </summary>
    /// <remarks>
    /// They're not configurable, because their keys are a part of the prices in the database: a currency which would
    /// disappear from a configuration would leave listings which nobody can buy.
    /// </remarks>
    public static IReadOnlyList<MarketCurrency> All { get; } =
    [
        new(14, 13, 0), // Jewel of Bless
        new(14, 14, 0), // Jewel of Soul
        new(14, 16, 0), // Jewel of Life
        new(12, 15, 0), // Jewel of Chaos
        new(DataModel.ItemExtensions.SilverMedalGroup, DataModel.ItemExtensions.SilverMedalNumber, DataModel.ItemExtensions.SilverMedalLevel),
        new(14, BoxOfLuck, 8), // Box of Kundun +1
        new(14, BoxOfLuck, 9), // Box of Kundun +2
        new(14, BoxOfLuck, 10), // Box of Kundun +3
        new(14, BoxOfLuck, 11), // Box of Kundun +4
        new(14, BoxOfLuck, 12), // Box of Kundun +5
    ];

    /// <summary>
    /// Gets the key, which identifies the currency in a price.
    /// </summary>
    public string Key { get; } = string.Create(CultureInfo.InvariantCulture, $"{Group}-{Number}-{Level}");

    /// <summary>
    /// Gets the name of the item.
    /// </summary>
    /// <param name="configuration">The game configuration.</param>
    /// <returns>The name; or the key, if the configuration doesn't contain the item.</returns>
    public string GetName(GameConfiguration configuration)
        => configuration.Items.FirstOrDefault(item => item.Group == this.Group && item.Number == this.Number)?.GetNameForLevel(this.Level) ?? this.Key;

    /// <summary>
    /// Determines whether an item is a piece, or a stack of pieces, of this currency.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns><c>true</c>, if it is.</returns>
    public bool Matches(Item item)
        => item.Definition is { } definition && definition.Group == this.Group && definition.Number == this.Number && item.Level == this.Level;
}
