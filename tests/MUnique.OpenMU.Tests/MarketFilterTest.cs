// <copyright file="MarketFilterTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic.GlobalMarket;

/// <summary>
/// Tests what the players find on the global market in the game client. The rules are the ones of the website.
/// </summary>
[TestFixture]
public class MarketFilterTest
{
    private static readonly MarketCurrency Bless = MarketCurrency.All.Single(currency => currency.Key == "14-13-0");

    /// <summary>
    /// Each item has the category under which the website shows it.
    /// </summary>
    /// <param name="group">The group of the item.</param>
    /// <param name="number">The number of the item.</param>
    /// <param name="expected">The expected category.</param>
    [TestCase(0, 0, MarketItemCategory.Weapons)]
    [TestCase(5, 9, MarketItemCategory.Weapons)]
    [TestCase(6, 0, MarketItemCategory.Shields)]
    [TestCase(7, 1, MarketItemCategory.Armor)]
    [TestCase(11, 1, MarketItemCategory.Armor)]
    [TestCase(12, 6, MarketItemCategory.Wings)]
    [TestCase(12, 7, MarketItemCategory.Others)]
    [TestCase(14, 13, MarketItemCategory.Others)]
    public void ItemHasCategory(int group, int number, MarketItemCategory expected)
        => Assert.That(MarketFilter.GetCategory(CreateItem(group: group, number: number)), Is.EqualTo(expected));

    /// <summary>
    /// The name of the item and the one of the seller are searched, in any case.
    /// </summary>
    /// <param name="text">The searched text.</param>
    /// <param name="expected">If set to <c>true</c>, the item is found.</param>
    [TestCase("", true)]
    [TestCase("kri", true)]
    [TestCase("MERCH", true)]
    [TestCase("bow", false)]
    public void TextIsSearched(string text, bool expected)
        => Assert.That(new MarketFilter(SearchText: text).Matches(CreateOffer(CreateItem())), Is.EqualTo(expected));

    /// <summary>
    /// An item is found with its class, currency and level only.
    /// </summary>
    [Test]
    public void ClassCurrencyAndLevelAreCompared()
    {
        var offer = CreateOffer(CreateItem(level: 9, classes: [1, 3]));

        Assert.That(new MarketFilter(CharacterClass: 3, Currency: Bless, MinimumLevel: 9).Matches(offer), Is.True);
        Assert.That(new MarketFilter(CharacterClass: 0).Matches(offer), Is.False);
        Assert.That(new MarketFilter(Currency: MarketCurrency.All.Last()).Matches(offer), Is.False);
        Assert.That(new MarketFilter(MinimumLevel: 10).Matches(offer), Is.False);
    }

    /// <summary>
    /// The level of a box is a part of its kind, so it's not found as a +9 item.
    /// </summary>
    [Test]
    public void LevelOfBoxIsNoLevel()
        => Assert.That(new MarketFilter(MinimumLevel: 1).Matches(CreateOffer(CreateItem(group: 14, number: 11, level: 9) with { Durability = null, Pieces = 1 })), Is.False);

    /// <summary>
    /// The usual option is found by its level.
    /// </summary>
    /// <param name="key">The key of the option.</param>
    /// <param name="value">The value of the option.</param>
    /// <param name="level">The level of the option.</param>
    [TestCase("damage", "+12", 3)]
    [TestCase("wizardryDamage", "+16", 4)]
    [TestCase("defense", "+4", 1)]
    [TestCase("defenseRate", "+15", 3)]
    [TestCase("healthRecovery", "+4%", 4)]
    [TestCase("maximumMana", "+3%", 3)]
    [TestCase("damage", "+2%", 0)]
    [TestCase("maximumHealth", "+4%", 0)]
    [TestCase("damage", "+Level/20", 0)]
    public void UsualOptionHasLevel(string key, string value, int level)
    {
        var offer = CreateOffer(CreateItem(options: new MarketItemOption(key, value)));

        Assert.That(new MarketFilter(MinimumOptionLevel: level).Matches(offer), Is.True);
        Assert.That(new MarketFilter(MinimumOptionLevel: level + 1).Matches(offer), Is.False);
    }

    /// <summary>
    /// Each option is found by its own filter and by no other one.
    /// </summary>
    /// <param name="key">The key of the option.</param>
    /// <param name="value">The value of the option.</param>
    /// <param name="expected">The filter which finds it.</param>
    [TestCase("excellentDamage", "+10%", MarketOptionFilter.ExcellentDamageChance)]
    [TestCase("damage", "+Level/20", MarketOptionFilter.DamageByLevel)]
    [TestCase("wizardryDamage", "+2%", MarketOptionFilter.DamageShare)]
    [TestCase("damage", "+16", MarketOptionFilter.None)]
    [TestCase("attackSpeed", "+7", MarketOptionFilter.AttackSpeed)]
    [TestCase("healthAfterKill", "", MarketOptionFilter.HealthAfterKill)]
    [TestCase("manaAfterKill", "", MarketOptionFilter.ManaAfterKill)]
    [TestCase("maximumHealth", "+4%", MarketOptionFilter.HealthShare)]
    [TestCase("maximumHealth", "+100", MarketOptionFilter.HealthAmount)]
    [TestCase("maximumMana", "+4%", MarketOptionFilter.ManaShare)]
    [TestCase("maximumMana", "+3%", MarketOptionFilter.None)]
    [TestCase("maximumMana", "+100", MarketOptionFilter.ManaAmount)]
    [TestCase("damageDecrease", "+4%", MarketOptionFilter.DamageDecrease)]
    [TestCase("reflect", "+5%", MarketOptionFilter.DamageReflection)]
    [TestCase("defenseRate", "+10%", MarketOptionFilter.DefenseRate)]
    [TestCase("defenseRate", "+5", MarketOptionFilter.None)]
    [TestCase("zen", "+40%", MarketOptionFilter.Money)]
    [TestCase("ignoreDefense", "+3%", MarketOptionFilter.IgnoreDefense)]
    public void OptionIsFound(string key, string value, MarketOptionFilter expected)
    {
        var offer = CreateOffer(CreateItem(options: new MarketItemOption(key, value)));

        var found = Enum.GetValues<MarketOptionFilter>()
            .Where(option => option != MarketOptionFilter.None && new MarketFilter(Options: option).Matches(offer))
            .ToList();

        Assert.That(found, Is.EquivalentTo(expected == MarketOptionFilter.None ? [] : new[] { expected }));
    }

    /// <summary>
    /// An item needs all wanted options.
    /// </summary>
    [Test]
    public void AllOptionsAreNeeded()
    {
        var offer = CreateOffer(CreateItem(options: new MarketItemOption("attackSpeed", "+7")) with { Luck = true, Excellent = true });

        Assert.That(new MarketFilter(Options: MarketOptionFilter.Luck | MarketOptionFilter.Excellent | MarketOptionFilter.AttackSpeed).Matches(offer), Is.True);
        Assert.That(new MarketFilter(Options: MarketOptionFilter.Luck | MarketOptionFilter.Skill).Matches(offer), Is.False);
    }

    /// <summary>
    /// The price sorts only with a currency, because different ones can't be compared.
    /// </summary>
    [Test]
    public void OffersAreSorted()
    {
        MarketOffer[] offers = [CreateOffer(CreateItem(level: 1), "14-13-0:5"), CreateOffer(CreateItem(level: 9), "14-13-0:2"), CreateOffer(CreateItem(level: 5), "14-13-0:9")];

        Assert.That(Sort(new MarketFilter()), Is.EqualTo(new[] { 1, 9, 5 }));
        Assert.That(Sort(new MarketFilter(SortOrder: MarketSortOrder.HighestLevel)), Is.EqualTo(new[] { 9, 5, 1 }));
        Assert.That(Sort(new MarketFilter(SortOrder: MarketSortOrder.LowestLevel)), Is.EqualTo(new[] { 1, 5, 9 }));
        Assert.That(Sort(new MarketFilter(SortOrder: MarketSortOrder.LowestPrice)), Is.EqualTo(new[] { 1, 9, 5 }));
        Assert.That(Sort(new MarketFilter(SortOrder: MarketSortOrder.LowestPrice, Currency: Bless)), Is.EqualTo(new[] { 9, 1, 5 }));
        Assert.That(Sort(new MarketFilter(SortOrder: MarketSortOrder.HighestPrice, Currency: Bless)), Is.EqualTo(new[] { 5, 1, 9 }));

        IEnumerable<int> Sort(MarketFilter filter) => filter.Sort(offers, _ => 0).Select(offer => offer.Item.Level);
    }

    /// <summary>
    /// Most items on sale are +0, so the better kind decides between items of the same level. Jewels and boxes have no
    /// level, so they come after all the others.
    /// </summary>
    [Test]
    public void ItemsOfSameLevelAreSortedByDropLevel()
    {
        MarketOffer[] offers =
        [
            CreateOffer(CreateItem(group: 14, number: 13) with { Durability = null, Pieces = 1 }),
            CreateOffer(CreateItem(number: 20)),
            CreateOffer(CreateItem(number: 90)),
            CreateOffer(CreateItem(number: 50, level: 10)),
            CreateOffer(CreateItem(number: 60)),
        ];

        Assert.That(Sort(MarketSortOrder.HighestLevel), Is.EqualTo(new[] { 50, 90, 60, 20, 13 }));
        Assert.That(Sort(MarketSortOrder.LowestLevel), Is.EqualTo(new[] { 20, 60, 90, 50, 13 }));

        // The number of each item is its drop level here.
        IEnumerable<int> Sort(MarketSortOrder order) => new MarketFilter(SortOrder: order).Sort(offers, item => item.Number).Select(offer => offer.Item.Number);
    }

    private static MarketItemDescription CreateItem(int group = 0, int number = 0, int level = 0, int[]? classes = null, params MarketItemOption[] options)
        => new("Kris", group, number, level, 20, null, false, false, false, options, classes ?? []);

    private static MarketOffer CreateOffer(MarketItemDescription item, string price = "14-13-0:3")
        => new(new Persistence.BasicModel.MarketListing { Id = Guid.NewGuid(), SellerName = "Merchant" }, item, MarketPrice.TryParse(price)!);
}
