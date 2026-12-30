// <copyright file="MedalOffer.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.MiniGames.Medals;

/// <summary>
/// An item which the <see cref="MedalMerchantPlugIn"/> sells for silver medals.
/// </summary>
/// <param name="Item">The offered item. The buyer gets a copy of it.</param>
/// <param name="SilverMedals">The price in silver medals.</param>
public sealed record MedalOffer(Item Item, int SilverMedals);
