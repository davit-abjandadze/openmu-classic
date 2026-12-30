// <copyright file="ItemExchangeConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.ItemExchange;

using MUnique.OpenMU.DataModel.Composition;
using MUnique.OpenMU.DataModel.Configuration.Items;

/// <summary>
/// The configuration of the <see cref="ItemExchangeChatCommandPlugIn"/>.
/// </summary>
public class ItemExchangeConfiguration
{
    /// <summary>
    /// The last item group of the weapons, which are the staffs. The shields follow.
    /// </summary>
    private const byte LastWeaponGroup = 5;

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
    /// Determines whether the item is a weapon. A shield isn't one.
    /// </summary>
    /// <param name="item">The definition of the item.</param>
    /// <returns><c>true</c> if it's a weapon.</returns>
    public static bool IsWeapon(ItemDefinition item) => item.Group <= LastWeaponGroup;

    /// <summary>
    /// Gets the tier which gives the item of the given name.
    /// </summary>
    /// <param name="itemName">The name of the item.</param>
    /// <returns>The tier, or <c>null</c> if the item can't be obtained.</returns>
    public ItemExchangeTier? FindTier(string itemName)
        => this.Tiers.FirstOrDefault(tier => tier.TargetItems.Any(name => string.Equals(name, itemName, StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// Gets the Box of Kundun level of an item which is given in.
    /// </summary>
    /// <param name="item">The definition of the item.</param>
    /// <returns>The level, or 0 if the item doesn't count as an item of a Box of Kundun.</returns>
    public int GetBoxOfKundunLevel(ItemDefinition item)
    {
        var name = item.Name.ValueInNeutralLanguage;
        return name is not null && this.FindTier(name) is { } tier && !tier.RefusedItems.Contains(name, StringComparer.OrdinalIgnoreCase)
            ? tier.BoxOfKundunLevel
            : 0;
    }

    /// <summary>
    /// Determines whether an excellent item can be given in for a target item.
    /// </summary>
    /// <param name="target">The item which the player wants.</param>
    /// <param name="input">The item which the player gives in.</param>
    /// <returns><c>true</c> if it can be given in.</returns>
    /// <remarks>
    /// The items of the Boxes of Kundun can't be told apart by their drop levels: the Dark Phoenix Armor (100) is above the
    /// Great Dragon Gloves (94). So these tiers take the listed items of their own and of higher boxes only.
    /// </remarks>
    public bool Accepts(ItemDefinition target, ItemDefinition input)
    {
        if (target.Name.ValueInNeutralLanguage is not { } targetName || this.FindTier(targetName) is not { } tier)
        {
            return false;
        }

        if (tier.BoxOfKundunLevel == 0)
        {
            return tier.Accepts(input.DropLevel);
        }

        return this.GetBoxOfKundunLevel(input) >= tier.BoxOfKundunLevel && (!IsWeapon(target) || IsWeapon(input));
    }

    /// <summary>
    /// Creates the default tiers: low (drop level 0 and more), middle (26 and more), high (44 and more), and the items of
    /// the Boxes of Kundun +3, +4 and +5 which are above them.
    /// A higher excellent item can be given in for a lower item, but not the other way round.
    /// </summary>
    /// <returns>The default tiers.</returns>
    public static List<ItemExchangeTier> CreateDefaultTiers() =>
    [
        .. CreateDropLevelTiers(),
        .. CreateBoxOfKundunTiers(),
    ];

    /// <summary>
    /// Creates the tiers of the Boxes of Kundun +3, +4 and +5, with their set pieces, weapons and shields which no other tier gives.
    /// The Dragon Shield isn't given at all, and the Elemental Shield isn't taken, because common monsters drop it as well.
    /// </summary>
    /// <returns>The tiers.</returns>
    public static List<ItemExchangeTier> CreateBoxOfKundunTiers() =>
    [
        new()
        {
            BoxOfKundunLevel = 3,
            TargetItems =
            [
                "Storm Crow Armor", "Storm Crow Pants", "Storm Crow Gloves", "Storm Crow Boots",
                "Crystal Sword", "Chaos Dragon Axe", "Elemental Mace",
                "Bill of Balrog",
                "Chaos Nature Bow", "Bluewing Crossbow", "Aquagold Crossbow",
                "Staff of Resurrection", "Chaos Lightning Staff",
            ],
        },
        new()
        {
            BoxOfKundunLevel = 4,
            TargetItems =
            [
                "Black Dragon Helm", "Black Dragon Armor", "Black Dragon Pants", "Black Dragon Gloves", "Black Dragon Boots",
                "Dark Phoenix Helm", "Dark Phoenix Armor", "Dark Phoenix Pants", "Dark Phoenix Gloves", "Dark Phoenix Boots",
                "Grand Soul Helm", "Grand Soul Armor", "Grand Soul Pants", "Grand Soul Gloves", "Grand Soul Boots",
                "Divine Helm", "Divine Armor", "Divine Pants", "Divine Gloves", "Divine Boots",
                "Thunder Hawk Armor", "Thunder Hawk Pants", "Thunder Hawk Gloves", "Thunder Hawk Boots",
                "Sword of Destruction", "Dark Breaker", "Thunder Blade",
                "Dragon Spear",
                "Saint Crossbow", "Celestial Bow", "Great Reign Crossbow",
                "Staff of Destruction", "Dragon Soul Staff",
                "Grand Soul Shield", "Elemental Shield",
            ],
            RefusedItems = ["Elemental Shield"],
        },
        new()
        {
            BoxOfKundunLevel = 5,
            TargetItems =
            [
                "Great Dragon Helm", "Great Dragon Armor", "Great Dragon Pants", "Great Dragon Gloves", "Great Dragon Boots",
                "Dark Soul Helm", "Dark Soul Armor", "Dark Soul Pants", "Dark Soul Gloves", "Dark Soul Boots",
                "Hurricane Armor", "Hurricane Pants", "Hurricane Gloves", "Hurricane Boots",
                "Red Spirit Helm", "Red Sprit Armor", "Red Spirit Pants", "Red Spirit Gloves", "Red Spirit Boots",
                "Knight Blade", "Dark Reign Blade", "Rune Blade",
                "Arrow Viper Bow",
                "Staff of Kundun",
            ],
        },
    ];

    private static List<ItemExchangeTier> CreateDropLevelTiers() =>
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
                "Serpent Shield", "Legendary Shield", "Bronze Shield",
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
        /// Gets or sets the level of the Box of Kundun whose items this tier gives (3 to 5), or 0 for a tier of drop levels.
        /// </summary>
        [Display(Name = "Box of Kundun level", Description = "0: the tier takes all excellent items of its drop levels. 3 to 5: it takes only the target items of this and of higher Boxes of Kundun, and weapons only for weapons; its drop levels don't matter.")]
        public int BoxOfKundunLevel { get; set; }

        /// <summary>
        /// Gets or sets the names of the target items of a Box of Kundun which can be obtained, but not given in for another item of the boxes.
        /// </summary>
        [Display(Name = "Items not taken", Description = "Only for a tier of a Box of Kundun: target items which can be obtained, but not given in for its other items.")]
        public IList<string> RefusedItems { get; set; } = [];

        /// <summary>
        /// Gets the drop levels as text, e.g. "26-43" or "44+".
        /// </summary>
        /// <returns>The drop levels as text.</returns>
        public string GetDropLevelText() => this.MaximumDropLevel > 0 ? $"{this.MinimumDropLevel}-{this.MaximumDropLevel}" : $"{this.MinimumDropLevel}+";

        /// <summary>
        /// Determines whether an item of the given drop level can be given in for this tier.
        /// It doesn't apply to the tiers of the Boxes of Kundun, see <see cref="ItemExchangeConfiguration.Accepts"/>.
        /// </summary>
        /// <param name="dropLevel">The drop level.</param>
        /// <returns><c>true</c> if it can be given in.</returns>
        public bool Accepts(int dropLevel) => dropLevel >= this.MinimumDropLevel && (this.MaximumDropLevel <= 0 || dropLevel <= this.MaximumDropLevel);
    }
}
