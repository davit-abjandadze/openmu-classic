// <copyright file="MarketOptionFilter.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

/// <summary>
/// The options which an item on the global market must have. They're the same as on the website (market.js).
/// </summary>
[Flags]
public enum MarketOptionFilter : uint
{
    /// <summary>
    /// The item may have any options.
    /// </summary>
    None = 0,

    /// <summary>
    /// The skill.
    /// </summary>
    Skill = 1 << 0,

    /// <summary>
    /// The luck.
    /// </summary>
    Luck = 1 << 1,

    /// <summary>
    /// Any excellent option.
    /// </summary>
    Excellent = 1 << 2,

    /// <summary>
    /// The chance of excellent damage of a weapon.
    /// </summary>
    ExcellentDamageChance = 1 << 3,

    /// <summary>
    /// The damage by the level of the character of a weapon.
    /// </summary>
    DamageByLevel = 1 << 4,

    /// <summary>
    /// The share of additional damage of a weapon.
    /// </summary>
    DamageShare = 1 << 5,

    /// <summary>
    /// The attack speed of a weapon.
    /// </summary>
    AttackSpeed = 1 << 6,

    /// <summary>
    /// The health after a kill of a weapon.
    /// </summary>
    HealthAfterKill = 1 << 7,

    /// <summary>
    /// The mana after a kill of a weapon.
    /// </summary>
    ManaAfterKill = 1 << 8,

    /// <summary>
    /// The share of maximum health of an armor.
    /// </summary>
    HealthShare = 1 << 9,

    /// <summary>
    /// The share of maximum mana of an armor.
    /// </summary>
    ManaShare = 1 << 10,

    /// <summary>
    /// The damage decrease of an armor.
    /// </summary>
    DamageDecrease = 1 << 11,

    /// <summary>
    /// The reflected damage of an armor.
    /// </summary>
    DamageReflection = 1 << 12,

    /// <summary>
    /// The share of defense rate of an armor.
    /// </summary>
    DefenseRate = 1 << 13,

    /// <summary>
    /// The additional money of an armor.
    /// </summary>
    Money = 1 << 14,

    /// <summary>
    /// The amount of maximum health of wings.
    /// </summary>
    HealthAmount = 1 << 15,

    /// <summary>
    /// The amount of maximum mana of wings.
    /// </summary>
    ManaAmount = 1 << 16,

    /// <summary>
    /// The chance of wings to ignore the defense.
    /// </summary>
    IgnoreDefense = 1 << 17,
}
