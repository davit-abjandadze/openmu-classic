// <copyright file="MarketListingExtensions.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.EntityFramework.Extensions.ModelBuilder;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MUnique.OpenMU.Persistence.EntityFramework.Model;

/// <summary>
/// Extensions for the <see cref="EntityTypeBuilder"/> of the <see cref="MarketListing"/>.
/// </summary>
internal static class MarketListingExtensions
{
    /// <summary>
    /// Applies the settings for the <see cref="MarketListing"/> entity.
    /// </summary>
    /// <param name="builder">The builder.</param>
    public static void Apply(this EntityTypeBuilder<MarketListing> builder)
    {
        builder.Property(listing => listing.SellerName).IsRequired();
        builder.Property(listing => listing.Price).IsRequired();
        builder.Property(listing => listing.ItemDescription).IsRequired();
        builder.HasIndex(listing => listing.AccountId);
        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(listing => listing.AccountId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
