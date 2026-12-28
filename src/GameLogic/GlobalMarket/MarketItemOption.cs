// <copyright file="MarketItemOption.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.GlobalMarket;

/// <summary>
/// An option in a <see cref="MarketItemDescription"/>.
/// </summary>
/// <param name="Key">The key of the text for the option; or the name of the attribute, if there is no key for it.</param>
/// <param name="Value">The value with its sign, e.g. +4%.</param>
public sealed record MarketItemOption(string Key, string Value);
