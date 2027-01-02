// <copyright file="OnlineRankingTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.Reflection;
using System.Text.Json.Nodes;
using System.Threading;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Legend;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;
using MUnique.OpenMU.Web.AdminPanel.API;
using MUnique.OpenMU.Web.AdminPanel.Operations;

/// <summary>
/// Tests for the ranking of the characters which are in the game right now.
/// </summary>
[TestFixture]
public class OnlineRankingTests
{
    private readonly List<Player> _firstServer = [];
    private readonly List<Player> _secondServer = [];
    private GameConfiguration _configuration = null!;
    private IPlayerContext _context = null!;
    private RankingReadOperations _operations = null!;

    /// <summary>
    /// Sets up two game servers without players.
    /// </summary>
    [SetUp]
    public void Setup()
    {
        this._firstServer.Clear();
        this._secondServer.Clear();
        var persistence = new InMemoryPersistenceContextProvider();
        using (var context = persistence.CreateNewContext())
        {
            this._configuration = context.CreateNew<GameConfiguration>();
        }

        this._context = persistence.CreateNewPlayerContext(this._configuration);
        var configurations = new Mock<IDataSource<GameConfiguration>>();
        configurations.Setup(c => c.GetOwnerAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(this._configuration);
        var servers = new Mock<IServerProvider>();
        servers.SetupGet(s => s.Servers).Returns([CreateServer(this._firstServer), Mock.Of<IManageableServer>(), CreateServer(this._secondServer)]);
        this._operations = new RankingReadOperations(persistence, configurations.Object, new PlugInManager([], NullLoggerFactory.Instance, null, null), servers.Object);
    }

    /// <summary>
    /// Disposes the context.
    /// </summary>
    [TearDown]
    public void TearDown() => this._context.Dispose();

    /// <summary>The players of all servers are ranked by resets, master level, level and experience, with their live values.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task PlayersOfAllServersAreRankedAsync()
    {
        this.AddPlayer(this._firstServer, "Level", 399, 0, 3);
        this.AddPlayer(this._firstServer, "Resets", 10, 0, 7);
        this.AddPlayer(this._secondServer, "Master", 390, 5, 3);
        this.AddPlayer(this._secondServer, "LessExperience", 200, 0, 1, experience: 10);
        this.AddPlayer(this._firstServer, "MoreExperience", 200, 0, 1, experience: 20);
        this._firstServer[0].Attributes![Stats.Level] = 400;
        await this.SaveOfflineCharacterAsync().ConfigureAwait(false);

        var entries = await this.GetEntriesAsync(100).ConfigureAwait(false);

        Assert.That(Names(entries), Is.EqualTo(new[] { "Resets", "Master", "Level", "MoreExperience", "LessExperience" }));
        var level = entries[2]!;
        Assert.That((int?)level["rank"], Is.EqualTo(3));
        Assert.That((int?)level["level"], Is.EqualTo(400));
        Assert.That((int?)level["resets"], Is.EqualTo(3));
        Assert.That((string?)level["characterClass"], Is.EqualTo("Dark Knight"));
        Assert.That(Names(await this.GetEntriesAsync(2).ConfigureAwait(false)), Is.EqualTo(new[] { "Resets", "Master" }));
    }

    /// <summary>Bots are ranked like players; templates, game masters and players without a selected character aren't ranked.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task BotsAreRankedButNoTemplatesAndGameMastersAsync()
    {
        this.AddPlayer(this._firstServer, "Bot", 2, 0, 0).Account!.IsBot = true;
        this.AddPlayer(this._firstServer, "Template", 400, 0, 9).Account!.IsTemplate = true;
        this.AddPlayer(this._firstServer, "Master", 400, 0, 9).SelectedCharacter!.CharacterStatus = CharacterStatus.GameMaster;
        this._firstServer.Add(CreatePlayer(this._configuration));
        this.AddPlayer(this._firstServer, "Player", 1, 0, 0);

        Assert.That(Names(await this.GetEntriesAsync(100).ConfigureAwait(false)), Is.EqualTo(new[] { "Bot", "Player" }));
    }

    /// <summary>The Legend mark is part of the online ranking, too.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task LegendIsMarkedAsync()
    {
        var account = this.AddPlayer(this._firstServer, "Donor", 2, 0, 0).Account!;
        this.AddPlayer(this._firstServer, "Other", 1, 0, 0);
        var grant = this._context.CreateNew<AccountAttributeGrant>();
        grant.Attribute = LegendPlugIn.Status;
        grant.Value = 1;
        grant.ValidUntil = DateTime.UtcNow.AddDays(1);
        account.AttributeGrants.Add(grant);
        await this._context.SaveChangesAsync().ConfigureAwait(false);

        var entries = await this.GetEntriesAsync(100).ConfigureAwait(false);

        Assert.That(entries.Select(e => (bool?)e!["legend"]), Is.EqualTo(new bool?[] { true, false }));
    }

    /// <summary>Without players the ranking is empty, and an invalid limit is refused like for the other rankings.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task EmptyRankingAndInvalidLimitAsync()
    {
        await this.SaveOfflineCharacterAsync().ConfigureAwait(false);

        Assert.That(await this.GetEntriesAsync(100).ConfigureAwait(false), Is.Empty);
        Assert.That(await new RankingController().OnlineCharactersAsync(this._operations, CancellationToken.None, 101).ConfigureAwait(false), Is.InstanceOf<BadRequestObjectResult>());
    }

    private static IEnumerable<string?> Names(JsonArray entries) => entries.Select(e => (string?)e!["name"]);

    private static IManageableServer CreateServer(IList<Player> players)
    {
        var context = new Mock<IGameServerContext>();
        context.Setup(c => c.GetPlayersAsync()).ReturnsAsync(players);
        var server = new Mock<IManageableServer>();
        server.As<IGameServerContextProvider>().SetupGet(s => s.Context).Returns(context.Object);
        return server.Object;
    }

    private static Player CreatePlayer(GameConfiguration configuration)
    {
        var context = new Mock<IGameServerContext>();
        context.SetupGet(c => c.LoggerFactory).Returns(NullLoggerFactory.Instance);
        context.SetupGet(c => c.Configuration).Returns(configuration);
        context.SetupGet(c => c.PersistenceContextProvider).Returns(new InMemoryPersistenceContextProvider());
        context.SetupGet(c => c.PlugInManager).Returns(new PlugInManager([], NullLoggerFactory.Instance, null, null));
        return new Player(context.Object);
    }

    private async ValueTask<JsonArray> GetEntriesAsync(int limit)
    {
        var result = await new RankingController().OnlineCharactersAsync(this._operations, CancellationToken.None, limit).ConfigureAwait(false);
        return ((JsonObject)((OkObjectResult)result).Value!)["entries"]!.AsArray();
    }

    /// <summary>Adds a player which already entered the world, without running the whole login for it.</summary>
    private Player AddPlayer(IList<Player> server, string name, int level, int masterLevel, int resets, long experience = 0)
    {
        var account = this._context.CreateNew<Account>();
        account.LoginName = name;
        var character = this.CreateCharacter(account, name, level, masterLevel, resets);
        character.Experience = experience;

        var player = CreatePlayer(this._configuration);
        player.Account = account;
        typeof(Player).GetField("_selectedCharacter", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(player, character);
        typeof(Player).GetProperty(nameof(Player.Attributes))!.SetValue(player, new ItemAwareAttributeSystem(account, character, this._configuration));
        server.Add(player);
        return player;
    }

    private Character CreateCharacter(Account account, string name, int level, int masterLevel, int resets)
    {
        var characterClass = this._context.CreateNew<CharacterClass>();
        characterClass.Name = "Dark Knight";
        var character = this._context.CreateNew<Character>();
        character.Name = name;
        character.CharacterClass = characterClass;
        character.Attributes.Add(this._context.CreateNew<StatAttribute>(Stats.Level, level));
        character.Attributes.Add(this._context.CreateNew<StatAttribute>(Stats.MasterLevel, masterLevel));
        character.Attributes.Add(this._context.CreateNew<StatAttribute>(Stats.Resets, resets));
        account.Characters.Add(character);
        return character;
    }

    private async ValueTask SaveOfflineCharacterAsync()
    {
        var account = this._context.CreateNew<Account>();
        account.LoginName = "offline";
        this.CreateCharacter(account, "Offline", 400, 200, 55);
        await this._context.SaveChangesAsync().ConfigureAwait(false);
    }
}
