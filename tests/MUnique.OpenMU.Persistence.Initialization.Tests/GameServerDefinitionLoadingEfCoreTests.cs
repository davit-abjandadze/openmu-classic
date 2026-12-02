// <copyright file="GameServerDefinitionLoadingEfCoreTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Tests;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence.EntityFramework;
using MUnique.OpenMU.Persistence.EntityFramework.Json;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests the loading of the <see cref="GameServerDefinition"/>s with the entity framework core, which requires a running postgres database.
/// It recreates the database.
/// </summary>
/// <remarks>
/// The game server container loads all definitions at the start. The order in which the database returns them
/// isn't defined; e.g. an update of a definition moves it to the end of the table in postgres.
/// </remarks>
[TestFixture]
internal class GameServerDefinitionLoadingEfCoreTests
{
    /// <summary>
    /// Loads the definition with a join requirement (the VIP server) as the first one of the database. Its
    /// requirement references an attribute definition of the configuration, which can only be resolved after
    /// the configuration of the server definition was loaded. It used to throw "There is no current configuration",
    /// so the server couldn't start anymore after e.g. the experience rate of the other server was changed.
    /// </summary>
    [Test]
    [Explicit("It requires a database, which gets recreated.")]
    public async Task DefinitionWithJoinRequirementCanBeLoadedFirstAsync()
    {
        JsonConverterRegistry.ClearConverters();
        JsonConverterRegistry.RegisterConverter(new LocalizedStringJsonConverter());
        JsonConverterRegistry.RegisterConverter(new BinaryAsHexJsonConverter());

        var contextProvider = new PersistenceContextProvider(new NullLoggerFactory(), null);
        (await contextProvider.ReCreateDatabaseAsync().ConfigureAwait(false)).Dispose();
        await new ClassicDataInitialization(contextProvider, new NullLoggerFactory()).CreateInitialDataAsync(2, false).ConfigureAwait(false);

        // An update of a row moves it to the end of the table, like saving the experience rate of server 0 does.
        await using (var context = new EntityDataContext())
        {
            await context.Database.ExecuteSqlRawAsync("""update config."GameServerDefinition" set "ExperienceRate" = "ExperienceRate" where "ServerID" = 0""").ConfigureAwait(false);
        }

        // A new provider, so that nothing is cached yet, like at the start of the server.
        var freshProvider = new PersistenceContextProvider(new NullLoggerFactory(), null);
        using var loadingContext = freshProvider.CreateNewConfigurationContext();
        var loaded = (await loadingContext.GetAsync<GameServerDefinition>().ConfigureAwait(false)).ToList();

        Assert.That(loaded.Select(d => d.ServerID), Is.EqualTo(new byte[] { 1, 0 }), "The VIP server should be loaded first.");
        Assert.That(loaded[0].JoinRequirements.Select(r => (r.Attribute?.Id, r.MinimumValue)), Is.EqualTo(new[] { ((Guid?)Stats.IsVip.Id, 1) }));
        Assert.That(loaded[1].JoinRequirements, Is.Empty);
    }
}
