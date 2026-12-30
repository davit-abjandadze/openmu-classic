// <copyright file="GameServer.Market.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameServer;

using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.GlobalMarket;
using MUnique.OpenMU.Interfaces;

/// <content>The global market, for the players who are in the game on this server.</content>
public sealed partial class GameServer : IGlobalMarket
{
    /// <inheritdoc />
    MarketSettings? IGlobalMarket.Settings
    {
        get
        {
            if (GlobalMarketPlugIn.GetActive(this._gameContext) is not { } plugIn)
            {
                return null;
            }

            var configuration = plugIn.Configuration ??= new GlobalMarketConfiguration();
            return new MarketSettings(
                configuration.MaximumListings,
                configuration.MaximumAmount,
                configuration.ListingDuration > TimeSpan.Zero ? configuration.ListingDuration.TotalHours : null,
                MarketCurrency.All.Select(currency => currency.Key).ToList());
        }
    }

    /// <inheritdoc />
    async ValueTask<MarketTrader?> IGlobalMarket.GetTraderAsync(string loginName)
    {
        if (await this.FindTraderAsync(loginName).ConfigureAwait(false) is not { } player)
        {
            return null;
        }

        var items = await GlobalMarketActions.GetSellableItemsAsync(player).ConfigureAwait(false);
        return new MarketTrader(player.Name, GlobalMarketActions.IsBusy(player), items);
    }

    /// <inheritdoc />
    async ValueTask<MarketActionResult> IGlobalMarket.SellAsync(string loginName, Guid itemId, string itemVersion, IReadOnlyDictionary<string, int> price, int? pieces)
        => await this.FindTraderAsync(loginName).ConfigureAwait(false) is { } player
            ? await GlobalMarketActions.SellAsync(player, itemId, itemVersion, price, pieces).ConfigureAwait(false)
            : MarketActionResult.NotInGame;

    /// <inheritdoc />
    async ValueTask<MarketActionResult> IGlobalMarket.BuyAsync(string loginName, Guid listingId)
        => await this.FindTraderAsync(loginName).ConfigureAwait(false) is { } player
            ? await GlobalMarketActions.BuyAsync(player, listingId).ConfigureAwait(false)
            : MarketActionResult.NotInGame;

    /// <inheritdoc />
    async ValueTask<MarketActionResult> IGlobalMarket.TakeAsync(string loginName, Guid listingId)
        => await this.FindTraderAsync(loginName).ConfigureAwait(false) is { } player
            ? await GlobalMarketActions.TakeAsync(player, listingId).ConfigureAwait(false)
            : MarketActionResult.NotInGame;

    private async ValueTask<Player?> FindTraderAsync(string loginName)
        => (await this._gameContext.GetPlayersAsync().ConfigureAwait(false))
            .FirstOrDefault(player => player.Account?.LoginName == loginName && player.SelectedCharacter is not null);
}
