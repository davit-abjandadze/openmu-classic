// <copyright file="GlobalBaseAttributeChangeTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests that a changed global base attribute value, e.g. the money amount rate edited in the admin panel,
/// is applied to the players which are already in the game.
/// </summary>
[TestFixture]
public class GlobalBaseAttributeChangeTest
{
    /// <summary>
    /// Tests that an online player gets the changed money amount rate without logging in again.
    /// </summary>
    [Test]
    public async ValueTask ChangedMoneyRateIsAppliedToOnlinePlayerAsync()
    {
        var gameConfiguration = PlayerTestHelper.CreateGameConfiguration();
        var moneyRate = new BasicModel.ConstValueAttribute(500, Stats.MoneyAmountRate, AggregateType.AddRaw) { Id = Guid.NewGuid() };
        gameConfiguration.GlobalBaseAttributeValues.Clear();
        gameConfiguration.GlobalBaseAttributeValues.Add(moneyRate);
        var changeMediator = new ConfigurationChangeMediator();
        var mapInitializer = new MapInitializer(gameConfiguration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        await using var gameContext = new GameContext(gameConfiguration, new InMemoryPersistenceContextProvider(), mapInitializer, new NullLoggerFactory(), new PlugInManager(null, new NullLoggerFactory(), null, null), NullDropGenerator.Instance, changeMediator);
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;
        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        await gameContext.AddPlayerAsync(player).ConfigureAwait(false);
        Assert.That(player.Attributes![Stats.MoneyAmountRate], Is.EqualTo(500));

        // That's what the persistence does with the cached configuration instance before it publishes the change.
        moneyRate.RawValue = 100;
        await changeMediator.HandleConfigurationChangedAsync(moneyRate.GetType(), moneyRate.Id, moneyRate).ConfigureAwait(false);

        Assert.That(player.Attributes[Stats.MoneyAmountRate], Is.EqualTo(100));
    }
}
