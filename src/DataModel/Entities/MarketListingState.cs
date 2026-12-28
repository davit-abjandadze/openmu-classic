// <copyright file="MarketListingState.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.DataModel.Entities;

/// <summary>
/// The state of a <see cref="MarketListing"/>.
/// </summary>
public enum MarketListingState
{
    /// <summary>
    /// The item is on sale; it's in the storage of the listing.
    /// </summary>
    OnSale = 0,

    /// <summary>
    /// The item was sold; the storage of the listing contains the payment until the seller gets it.
    /// </summary>
    Sold = 1,
}
