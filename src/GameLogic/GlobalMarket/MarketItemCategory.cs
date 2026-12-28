// <copyright file="MarketItemCategory.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

/// <summary>
/// The categories of items on the global market.
/// </summary>
public enum MarketItemCategory
{
    /// <summary>
    /// All items.
    /// </summary>
    All,

    /// <summary>
    /// The weapons.
    /// </summary>
    Weapons,

    /// <summary>
    /// The shields.
    /// </summary>
    Shields,

    /// <summary>
    /// The helms, armors, pants, gloves and boots.
    /// </summary>
    Armor,

    /// <summary>
    /// The wings.
    /// </summary>
    Wings,

    /// <summary>
    /// All other items.
    /// </summary>
    Others,
}
