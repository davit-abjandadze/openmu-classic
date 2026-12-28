// <copyright file="MarketItemDescription.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Attributes;
using MUnique.OpenMU.DataModel.Configuration.Items;
using MUnique.OpenMU.GameLogic.Attributes;

/// <summary>
/// Describes an item for showing it outside of the game, without texts which depend on a language.
/// </summary>
/// <param name="Name">The name of the item, with its level.</param>
/// <param name="Group">The group of the item.</param>
/// <param name="Number">The number of the item.</param>
/// <param name="Level">The level of the item.</param>
/// <param name="Durability">The durability of an item which can be worn; otherwise, <c>null</c>.</param>
/// <param name="Pieces">The number of pieces of a stack; otherwise, <c>null</c>.</param>
/// <param name="Skill">A value indicating whether the item has a skill.</param>
/// <param name="Luck">A value indicating whether the item has luck.</param>
/// <param name="Excellent">A value indicating whether the item is excellent.</param>
/// <param name="Options">The other options.</param>
/// <param name="Classes">
/// The character classes which can use the item: 0 for the Dark Wizard, 1 for the Dark Knight, 2 for the Fairy Elf and so on.
/// Each of them stands for its further classes, too. It's empty for an item which isn't restricted to classes.
/// </param>
public sealed record MarketItemDescription(
    string Name,
    int Group,
    int Number,
    int Level,
    int? Durability,
    int? Pieces,
    bool Skill,
    bool Luck,
    bool Excellent,
    IReadOnlyList<MarketItemOption> Options,
    IReadOnlyList<int> Classes)
{
    /// <summary>
    /// The numbers of a character class and its further classes are in the same block of this size.
    /// </summary>
    private const int NumbersPerClass = 4;

    /// <summary>
    /// The length of the version, which is enough to notice every change.
    /// </summary>
    private const int VersionLength = 16;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly Dictionary<Guid, string> OptionKeys = new()
    {
        [Stats.MoneyAmountRate.Id] = "zen",
        [Stats.DefenseRatePvm.Id] = "defenseRate",
        [Stats.DamageReflection.Id] = "reflect",
        [Stats.ArmorDamageDecrease.Id] = "damageDecrease",
        [Stats.MaximumMana.Id] = "maximumMana",
        [Stats.MaximumHealth.Id] = "maximumHealth",
        [Stats.ManaAfterMonsterKillMultiplier.Id] = "manaAfterKill",
        [Stats.HealthAfterMonsterKillMultiplier.Id] = "healthAfterKill",
        [Stats.AttackSpeedAny.Id] = "attackSpeed",
        [Stats.PhysicalBaseDmgIncrease.Id] = "damage",
        [Stats.PhysicalBaseDmg.Id] = "damage",
        [Stats.BaseDamageBonus.Id] = "damage",
        [Stats.WizardryBaseDmgIncrease.Id] = "wizardryDamage",
        [Stats.WizardryBaseDmg.Id] = "wizardryDamage",
        [Stats.ExcellentDamageChance.Id] = "excellentDamage",
        [Stats.DefenseBase.Id] = "defense",
        [Stats.HealthRecoveryMultiplier.Id] = "healthRecovery",
        [Stats.DefenseIgnoreChance.Id] = "ignoreDefense",
        [Stats.MaximumAbility.Id] = "maximumAbility",
        [Stats.DamageReceiveDecrement.Id] = "damageReceived",
    };

    /// <summary>
    /// Describes an item.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>The description.</returns>
    public static MarketItemDescription Create(Item item)
    {
        var definition = item.Definition ?? throw new ArgumentException("The item has no definition.", nameof(item));
        return new MarketItemDescription(
            MarketItemNames.GetName(definition, item.Level),
            definition.Group,
            definition.Number,
            item.Level,
            item.IsWearable() ? (int)item.Durability : null,
            item.IsStackable() ? (int)item.Durability : null,
            item.HasSkill,
            item.ItemOptions.Any(link => link.ItemOption?.OptionType == ItemOptionTypes.Luck),
            item.ItemOptions.Any(link => link.ItemOption?.OptionType == ItemOptionTypes.Excellent),
            item.ItemOptions
                .Where(link => link.ItemOption is { } option && option.OptionType != ItemOptionTypes.Luck)
                .OrderByDescending(link => link.ItemOption!.OptionType == ItemOptionTypes.Excellent)
                .ThenBy(link => link.ItemOption!.Number)
                .Select(link => DescribeOption(link, item.Level))
                .OfType<MarketItemOption>()
                .ToList(),
            definition.QualifiedCharacters.Select(characterClass => characterClass.Number / NumbersPerClass).Distinct().Order().ToList());
    }

    /// <summary>
    /// Reads a description from its JSON.
    /// </summary>
    /// <param name="json">The JSON.</param>
    /// <returns>The description.</returns>
    public static MarketItemDescription? FromJson(string json) => JsonSerializer.Deserialize<MarketItemDescription>(json, JsonOptions);

    /// <summary>
    /// Converts the description to JSON.
    /// </summary>
    /// <returns>The JSON.</returns>
    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>
    /// Gets the version of the item, which is another one after each change which the description shows.
    /// </summary>
    /// <returns>The version.</returns>
    public string GetVersion() => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(this.ToJson())))[..VersionLength];

    /// <summary>
    /// Creates an item which looks like the described one, e.g. for showing an item which already belongs to somebody else.
    /// </summary>
    /// <param name="definition">The definition of the item.</param>
    /// <returns>The item, which isn't stored anywhere.</returns>
    public Item CreateItem(ItemDefinition definition)
    {
        var item = new TemporaryItem
        {
            Definition = definition,
            Level = (byte)this.Level,
            Durability = this.Pieces ?? this.Durability ?? definition.Durability,
            HasSkill = this.Skill,
        };

        // An option of a Jewel of Harmony can have the same description as a usual one, which is far more likely.
        var remaining = this.Options.ToList();
        foreach (var option in definition.PossibleItemOptions.SelectMany(options => options.PossibleOptions).OrderBy(option => option.OptionType == ItemOptionTypes.HarmonyOption))
        {
            var link = option.LevelDependentOptions.Select(o => o.Level).Prepend(0)
                .Select(level => new ItemOptionLink { ItemOption = option, Level = level })
                .FirstOrDefault(link => option.OptionType == ItemOptionTypes.Luck ? this.Luck : DescribeOption(link, item.Level) is { } described && remaining.Remove(described));
            if (link is not null)
            {
                item.ItemOptions.Add(link);
            }
        }

        return item;
    }

    private static MarketItemOption? DescribeOption(ItemOptionLink link, byte itemLevel)
    {
        var option = link.ItemOption!;
        var optionLevel = option.LevelType == LevelType.ItemLevel ? itemLevel : link.Level;
        var powerUp = option.LevelDependentOptions.FirstOrDefault(o => o.Level == optionLevel)?.PowerUpDefinition ?? option.PowerUpDefinition;
        if (powerUp is not { TargetAttribute: { } attribute, Boost: { } boost })
        {
            return null;
        }

        return new MarketItemOption(OptionKeys.GetValueOrDefault(attribute.Id) ?? attribute.Designation?.ToString() ?? string.Empty, DescribeValue(boost));
    }

    private static string DescribeValue(PowerUpDefinitionValue boost)
    {
        // E.g. damage +level/20.
        if (boost.RelatedValues.FirstOrDefault() is { InputOperand: > 0 and < 1 } relation && relation.InputAttribute == Stats.TotalLevel)
        {
            return string.Create(CultureInfo.InvariantCulture, $"+Level/{Math.Round(1 / relation.InputOperand)}");
        }

        var value = boost.ConstantValue.Value;
        if (boost.ConstantValue.AggregateType == AggregateType.Multiplicate)
        {
            return DescribePercentage(value - 1);
        }

        return Math.Abs(value) < 1 ? DescribePercentage(value) : string.Create(CultureInfo.InvariantCulture, $"{value:+0.##;-0.##}");
    }

    private static string DescribePercentage(float value) => string.Create(CultureInfo.InvariantCulture, $"{Math.Round(value * 100, 1):+0.#;-0.#}%");
}
