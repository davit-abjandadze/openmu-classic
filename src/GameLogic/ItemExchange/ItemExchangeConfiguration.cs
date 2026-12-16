// <copyright file="ItemExchangeConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.ItemExchange;

using MUnique.OpenMU.DataModel.Composition;

/// <summary>
/// The configuration of the <see cref="ItemExchangeChatCommandPlugIn"/>.
/// </summary>
public class ItemExchangeConfiguration
{
    /// <summary>
    /// Gets or sets the number of excellent items which are exchanged for one target item.
    /// </summary>
    [Display(Name = "Required excellent items")]
    public int RequiredItems { get; set; } = 3;

    /// <summary>
    /// Gets or sets the chance in percent of a second excellent option.
    /// </summary>
    [Display(Name = "Chance of two excellent options (%)")]
    public int TwoOptionsChance { get; set; } = 25;

    /// <summary>
    /// Gets or sets the chance in percent of a third excellent option.
    /// </summary>
    [Display(Name = "Chance of three excellent options (%)")]
    public int ThreeOptionsChance { get; set; } = 5;

    /// <summary>
    /// Gets or sets the chance in percent of the luck option.
    /// </summary>
    [Display(Name = "Chance of luck (%)")]
    public int LuckChance { get; set; } = 50;

    /// <summary>
    /// Gets or sets the maximum level of the additional option (1 = +4, 2 = +8, 3 = +12). It's random from none up to this level.
    /// </summary>
    [Display(Name = "Maximum option level", Description = "The additional option is random from none up to this level (1 = +4, 2 = +8, 3 = +12).")]
    public int MaximumOptionLevel { get; set; } = 3;

    /// <summary>
    /// Gets or sets the tiers of the exchange. Each tier takes excellent items of its drop levels and gives its target items.
    /// </summary>
    [Display(Name = "Tiers", Description = "Each tier takes excellent items of its drop levels and gives one of its target items.")]
    [MemberOfAggregate]
    [ScaffoldColumn(true)]
    public ICollection<ItemExchangeTier> Tiers { get; set; } = CreateDefaultTiers();

    /// <summary>
    /// Gets the tier which gives the item of the given name.
    /// </summary>
    /// <param name="itemName">The name of the item.</param>
    /// <returns>The tier, or <c>null</c> if the item can't be obtained.</returns>
    public ItemExchangeTier? FindTier(string itemName)
        => this.Tiers.FirstOrDefault(tier => tier.TargetItems.Any(name => string.Equals(name, itemName, StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// Creates the default tiers: low (drop level 0 and more), middle (26 and more) and high (44 and more).
    /// A higher excellent item can be given in for a lower item, but not the other way round.
    /// </summary>
    /// <returns>The default tiers.</returns>
    public static List<ItemExchangeTier> CreateDefaultTiers() =>
    [
        new()
        {
            MinimumDropLevel = 0,
            MaximumDropLevel = 0,
            TargetItems =
            [
                "Leather Helm", "Leather Armor", "Leather Pants", "Leather Gloves", "Leather Boots",
                "Pad Helm", "Pad Armor", "Pad Pants", "Pad Gloves", "Pad Boots",
                "Vine Helm", "Vine Armor", "Vine Pants", "Vine Gloves", "Vine Boots",
                "Bronze Helm", "Bronze Armor", "Bronze Pants", "Bronze Gloves", "Bronze Boots",
                "Silk Helm", "Silk Armor", "Silk Pants", "Silk Gloves", "Silk Boots",
                "Bone Helm", "Bone Armor", "Bone Pants", "Bone Gloves", "Bone Boots",
                "Scale Helm", "Scale Armor", "Scale Pants", "Scale Gloves", "Scale Boots",
                "Kris", "Gladius", "Falchion", "Serpent Sword",
                "Tomahawk", "Elven Axe",
                "Halberd", "Spear", "Giant Trident",
                "Elven Bow", "Arquebus", "Battle Bow",
                "Angelic Staff", "Serpent Staff",
                "Big Round Shield", "Elven Shield", "Plate Shield",
            ],
        },
        new()
        {
            MinimumDropLevel = 26,
            MaximumDropLevel = 0,
            TargetItems =
            [
                "Wind Helm", "Wind Armor", "Wind Pants", "Wind Gloves", "Wind Boots",
                "Sphinx Mask", "Sphinx Armor", "Sphinx Pants", "Sphinx Gloves", "Sphinx Boots",
                "Brass Helm", "Brass Armor", "Brass Pants", "Brass Gloves", "Brass Boots",
                "Spirit Helm", "Spirit Armor", "Spirit Pants", "Spirit Gloves", "Spirit Boots",
                "Plate Helm", "Plate Armor", "Plate Pants", "Plate Gloves", "Plate Boots",
                "Sword of Salamander", "Blade", "Light Saber",
                "Battle Axe", "Nikkea Axe", "Great Hammer",
                "Berdysh", "Light Spear",
                "Light Crossbow", "Tiger Bow",
                "Thunder Staff",
                "Spiked Shield", "Dragon Slayer Shield", "Tower Shield",
            ],
        },
        new()
        {
            MinimumDropLevel = 44,
            MaximumDropLevel = 0,
            TargetItems =
            [
                "Dragon Helm", "Dragon Armor", "Dragon Pants", "Dragon Gloves", "Dragon Boots",
                "Legendary Helm", "Legendary Armor", "Legendary Pants", "Legendary Gloves", "Legendary Boots",
                "Guardian Helm", "Guardian Armor", "Guardian Pants", "Guardian Gloves", "Guardian Boots",
                "Legendary Sword", "Double Blade", "Giant Sword", "Heliacal Sword", "Lighting Sword",
                "Larkan Axe", "Crescent Axe",
                "Serpent Spear", "Great Scythe",
                "Serpent Crossbow", "Silver Bow",
                "Gorgon Staff", "Legendary Staff",
                "Serpent Shield", "Legendary Shield", "Bronze Shield", "Dragon Shield",
            ],
        },
    ];

    /// <summary>
    /// A tier of the exchange: the drop levels of the excellent items which are given in, and the items which can be obtained for them.
    /// </summary>
    public class ItemExchangeTier
    {
        /// <summary>
        /// Gets or sets the minimum drop level of the excellent items which are given in.
        /// </summary>
        [Display(Name = "Minimum drop level")]
        public int MinimumDropLevel { get; set; }

        /// <summary>
        /// Gets or sets the maximum drop level of the excellent items which are given in; 0 means no limit.
        /// </summary>
        [Display(Name = "Maximum drop level", Description = "0 means no limit.")]
        public int MaximumDropLevel { get; set; }

        /// <summary>
        /// Gets or sets the names of the items which can be obtained.
        /// </summary>
        [Display(Name = "Target items", Description = "The names of the items which can be obtained, e.g. 'Dragon Armor'.")]
        public IList<string> TargetItems { get; set; } = [];

        /// <summary>
        /// Gets the drop levels as text, e.g. "26-43" or "44+".
        /// </summary>
        /// <returns>The drop levels as text.</returns>
        public string GetDropLevelText() => this.MaximumDropLevel > 0 ? $"{this.MinimumDropLevel}-{this.MaximumDropLevel}" : $"{this.MinimumDropLevel}+";

        /// <summary>
        /// Determines whether an item of the given drop level can be given in for this tier.
        /// </summary>
        /// <param name="dropLevel">The drop level.</param>
        /// <returns><c>true</c> if it can be given in.</returns>
        public bool Accepts(int dropLevel) => dropLevel >= this.MinimumDropLevel && (this.MaximumDropLevel <= 0 || dropLevel <= this.MaximumDropLevel);
    }
}
