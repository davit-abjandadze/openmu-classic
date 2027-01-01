// <copyright file="MarketFilter.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

using System.Globalization;

/// <summary>
/// What a player looks for on the global market in the game client. The rules are the same as on the website (market.js),
/// except for the order by the level.
/// </summary>
/// <param name="Category">The category.</param>
/// <param name="CharacterClass">The number of the class which can use the item, like in <see cref="MarketItemDescription.Classes"/>; <c>null</c> for all.</param>
/// <param name="Currency">The currency which the price contains; <c>null</c> for all.</param>
/// <param name="MinimumLevel">The minimum level of the item.</param>
/// <param name="MinimumOptionLevel">The minimum level of the usual option, e.g. 4 for +16 damage.</param>
/// <param name="Options">The options which the item must have.</param>
/// <param name="SearchText">A part of the name of the item or its seller.</param>
/// <param name="SortOrder">The order.</param>
public sealed record MarketFilter(
    MarketItemCategory Category = MarketItemCategory.All,
    int? CharacterClass = null,
    MarketCurrency? Currency = null,
    int MinimumLevel = 0,
    int MinimumOptionLevel = 0,
    MarketOptionFilter Options = MarketOptionFilter.None,
    string SearchText = "",
    MarketSortOrder SortOrder = MarketSortOrder.Newest)
{
    private const char ShareSign = '%';

    /// <summary>
    /// The smallest share of health or mana which is an excellent option. The usual option of a ring is smaller.
    /// </summary>
    private const float SmallestExcellentShare = 4;

    /// <summary>
    /// What one level of the usual option adds, when it's an amount.
    /// </summary>
    private static readonly Dictionary<string, float> AmountPerOptionLevel = new()
    {
        ["damage"] = 4,
        ["wizardryDamage"] = 4,
        ["defense"] = 4,
        ["defenseRate"] = 5,
    };

    private static readonly Dictionary<MarketOptionFilter, Func<MarketItemOption, bool>> OptionRules = new()
    {
        [MarketOptionFilter.ExcellentDamageChance] = option => option.Key == "excellentDamage",
        [MarketOptionFilter.DamageByLevel] = option => IsDamage(option) && option.Value.StartsWith("+Level", StringComparison.Ordinal),
        [MarketOptionFilter.DamageShare] = option => IsDamage(option) && GetShare(option) > 0,
        [MarketOptionFilter.AttackSpeed] = option => option.Key == "attackSpeed",
        [MarketOptionFilter.HealthAfterKill] = option => option.Key == "healthAfterKill",
        [MarketOptionFilter.ManaAfterKill] = option => option.Key == "manaAfterKill",
        [MarketOptionFilter.HealthShare] = option => option.Key == "maximumHealth" && GetShare(option) >= SmallestExcellentShare,
        [MarketOptionFilter.ManaShare] = option => option.Key == "maximumMana" && GetShare(option) >= SmallestExcellentShare,
        [MarketOptionFilter.DamageDecrease] = option => option.Key == "damageDecrease",
        [MarketOptionFilter.DamageReflection] = option => option.Key == "reflect",
        [MarketOptionFilter.DefenseRate] = option => option.Key == "defenseRate" && GetShare(option) > 0,
        [MarketOptionFilter.Money] = option => option.Key == "zen",
        [MarketOptionFilter.HealthAmount] = option => option.Key == "maximumHealth" && !IsShare(option),
        [MarketOptionFilter.ManaAmount] = option => option.Key == "maximumMana" && !IsShare(option),
        [MarketOptionFilter.IgnoreDefense] = option => option.Key == "ignoreDefense",
    };

    /// <summary>
    /// Gets the category of an item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>The category.</returns>
    public static MarketItemCategory GetCategory(MarketItemDescription item)
        => item switch
        {
            { Group: < 6 } => MarketItemCategory.Weapons,
            { Group: 6 } => MarketItemCategory.Shields,
            { Group: < 12 } => MarketItemCategory.Armor,
            { Group: 12, Number: < 7 } => MarketItemCategory.Wings,
            _ => MarketItemCategory.Others,
        };

    /// <summary>
    /// Determines whether an item is what the player looks for, without regard to the <see cref="Category"/>.
    /// </summary>
    /// <param name="offer">The item on sale.</param>
    /// <returns><c>true</c>, if it is.</returns>
    public bool Matches(MarketOffer offer)
    {
        var item = offer.Item;
        return (this.CharacterClass is not { } characterClass || item.Classes.Contains(characterClass))
            && (this.Currency is null || this.GetAmount(offer) > 0)
            && GetLevel(item) >= this.MinimumLevel
            && (this.MinimumOptionLevel <= 0 || GetOptionLevel(item) >= this.MinimumOptionLevel)
            && this.HasOptions(item)
            && (this.SearchText.Length == 0
                || item.Name.Contains(this.SearchText, StringComparison.OrdinalIgnoreCase)
                || offer.Listing.SellerName.Contains(this.SearchText, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Puts the items into the order which the player wants.
    /// </summary>
    /// <param name="offers">The items, the newest ones first.</param>
    /// <param name="getDropLevel">Gets the drop level of an item, which orders the items of the same level.</param>
    /// <returns>The ordered items.</returns>
    public IEnumerable<MarketOffer> Sort(IEnumerable<MarketOffer> offers, Func<MarketItemDescription, int> getDropLevel)
        => this.SortOrder switch
        {
            // Jewels and boxes have no level, so they come last in both directions.
            MarketSortOrder.HighestLevel => offers.OrderByDescending(offer => HasLevel(offer.Item))
                .ThenByDescending(offer => GetLevel(offer.Item))
                .ThenByDescending(offer => getDropLevel(offer.Item)),
            MarketSortOrder.LowestLevel => offers.OrderByDescending(offer => HasLevel(offer.Item))
                .ThenBy(offer => GetLevel(offer.Item))
                .ThenBy(offer => getDropLevel(offer.Item)),
            MarketSortOrder.LowestPrice when this.Currency is not null => offers.OrderBy(this.GetAmount),
            MarketSortOrder.HighestPrice when this.Currency is not null => offers.OrderByDescending(this.GetAmount),
            _ => offers,
        };

    /// <summary>
    /// The level of a jewel or box isn't one for the players, but a part of its kind.
    /// </summary>
    private static int GetLevel(MarketItemDescription item) => HasLevel(item) ? item.Level : 0;

    private static bool HasLevel(MarketItemDescription item) => item.Durability is not null;

    private static float GetOptionLevel(MarketItemDescription item) => item.Options.Select(GetOptionLevel).DefaultIfEmpty().Max();

    private static float GetOptionLevel(MarketItemOption option)
    {
        if (IsShare(option))
        {
            var share = GetShare(option);
            return option.Key == "healthRecovery" || (option.Key is "maximumMana" or "maximumAbility" && share < SmallestExcellentShare) ? share : 0;
        }

        return AmountPerOptionLevel.TryGetValue(option.Key, out var amount)
            && float.TryParse(option.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                ? value / amount
                : 0;
    }

    private static bool IsDamage(MarketItemOption option) => option.Key is "damage" or "wizardryDamage";

    private static bool IsShare(MarketItemOption option) => option.Value.EndsWith(ShareSign);

    private static float GetShare(MarketItemOption option)
        => IsShare(option) && float.TryParse(option.Value.AsSpan(0, option.Value.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var share) ? share : 0;

    private bool HasOptions(MarketItemDescription item)
        => (!this.Options.HasFlag(MarketOptionFilter.Skill) || item.Skill)
            && (!this.Options.HasFlag(MarketOptionFilter.Luck) || item.Luck)
            && (!this.Options.HasFlag(MarketOptionFilter.Excellent) || item.Excellent)
            && OptionRules.All(rule => !this.Options.HasFlag(rule.Key) || item.Options.Any(rule.Value));

    private int GetAmount(MarketOffer offer) => offer.Price.Parts.FirstOrDefault(part => part.Currency == this.Currency).Amount;
}
