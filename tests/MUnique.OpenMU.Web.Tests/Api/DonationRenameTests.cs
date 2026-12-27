// <copyright file="DonationRenameTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.Threading;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.AccountLinking;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Web.AdminPanel.API;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests for the new character name as a reward of the <see cref="DonationController"/>, and for the guild list of the website.
/// </summary>
[TestFixture]
public class DonationRenameTests
{
    private InMemoryPersistenceContextProvider _persistence = null!;
    private GameConfiguration _configuration = null!;
    private DonationController _controller = null!;
    private AccountReadOperations _readOperations = null!;
    private Dictionary<string, byte> _online = null!;
    private Guid _hunterId;
    private Guid _elfId;

    /// <summary>
    /// Sets up an offline account with two characters and another account.
    /// </summary>
    /// <returns>The task.</returns>
    [SetUp]
    public async Task SetupAsync()
    {
        this._persistence = new InMemoryPersistenceContextProvider();
        using (var context = this._persistence.CreateNewContext())
        {
            this._configuration = context.CreateNew<GameConfiguration>();
            this._configuration.CharacterNameRegex = "^[a-zA-Z0-9]{3,10}$";
        }

        using (var context = this._persistence.CreateNewPlayerContext(this._configuration))
        {
            foreach (var (loginName, characters) in new[] { ("donor", new[] { "Hunter", "Mage" }), ("other", ["Elf"]) })
            {
                var account = context.CreateNew<Account>();
                account.LoginName = loginName;
                foreach (var name in characters)
                {
                    var character = context.CreateNew<Character>();
                    character.Name = name;
                    account.Characters.Add(character);
                    this._hunterId = name == "Hunter" ? character.GetId() : this._hunterId;
                    this._elfId = name == "Elf" ? character.GetId() : this._elfId;
                }

                var link = context.CreateNew<AccountExternalLink>();
                link.AccountId = account.GetId();
                link.Provider = AccountLinkService.DiscordProvider;
                link.CharacterName = characters[0];
            }

            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        this._online = [];
        var login = new Mock<ILoginServer>();
        login.Setup(l => l.GetSnapshotAsync()).Returns(() => ValueTask.FromResult(this._online));
        var configurations = new Mock<IDataSource<GameConfiguration>>();
        configurations.Setup(c => c.GetOwnerAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(this._configuration);
        this._controller = new DonationController(new AccountWriteOperations(this._persistence, configurations.Object, login.Object, AdminOperationTestServices.CreateExecutor()));
        this._readOperations = new AccountReadOperations(this._persistence, configurations.Object, login.Object);
    }

    /// <summary>The character, and the Discord link which shows it, get the new name; nothing else changes.</summary>
    /// <param name="newName">The new name.</param>
    /// <returns>The task.</returns>
    [TestCase("Hunter2")]
    [TestCase("HUNTER")]
    public async Task CharacterGetsNewNameAsync(string newName)
    {
        var result = await this.RenameAsync("Hunter", newName).ConfigureAwait(false);

        Assert.That((string?)result["loginName"], Is.EqualTo("donor"));
        Assert.That((string?)result["characterName"], Is.EqualTo(newName));
        Assert.That(await this.GetNamesAsync("donor").ConfigureAwait(false), Is.EquivalentTo(new[] { newName, "Mage" }));
        Assert.That(await this.GetNamesAsync("other").ConfigureAwait(false), Is.EqualTo(new[] { "Elf" }));
        Assert.That(await this.GetLinkedNameAsync("donor").ConfigureAwait(false), Is.EqualTo(newName));
        Assert.That(await this.GetLinkedNameAsync("other").ConfigureAwait(false), Is.EqualTo("Elf"));
    }

    /// <summary>A refused name changes nothing.</summary>
    /// <param name="characterName">The current name.</param>
    /// <param name="newName">The new name.</param>
    /// <param name="isOnline">If set to <c>true</c>, the account is in the game.</param>
    /// <returns>The task.</returns>
    [TestCase("Nobody", "Hunter2", false)]
    [TestCase("hunter", "Hunter2", false)]
    [TestCase("Hunter", "Hunter", false)]
    [TestCase("Hunter", "Elf", false)]
    [TestCase("Hunter", "ELF", false)]
    [TestCase("Hunter", "mage", false)]
    [TestCase("Hunter", "ab", false)]
    [TestCase("Hunter", "Hunter 2", false)]
    [TestCase("Hunter", "", false)]
    [TestCase("Hunter", "Hunter2", true)]
    public async Task RefusedNameChangesNothingAsync(string characterName, string newName, bool isOnline)
    {
        if (isOnline)
        {
            this._online.Add("donor", 0);
        }

        Assert.That(async () => await this.RenameAsync(characterName, newName).ConfigureAwait(false), Throws.InstanceOf<AdminOperationException>());

        Assert.That(await this.GetNamesAsync("donor").ConfigureAwait(false), Is.EquivalentTo(new[] { "Hunter", "Mage" }));
        Assert.That(await this.GetLinkedNameAsync("donor").ConfigureAwait(false), Is.EqualTo("Hunter"));
    }

    /// <summary>Nobody can rename the character of another account.</summary>
    /// <param name="loginName">The login name of the donor.</param>
    /// <returns>The task.</returns>
    [TestCase("other")]
    [TestCase("")]
    [TestCase(null)]
    public async Task OnlyOwnCharactersAsync(string? loginName)
    {
        Assert.That(
            async () => await this._controller.RenameAsync(new DonationRenameRequest(loginName, "Hunter", "Hunter2", "OLD-TEST"), CancellationToken.None).ConfigureAwait(false),
            Throws.InstanceOf<AdminOperationException>().With.Message.EqualTo("Character not found."));

        Assert.That(await this.GetNamesAsync("donor").ConfigureAwait(false), Is.EquivalentTo(new[] { "Hunter", "Mage" }));
    }

    /// <summary>The website can ask for a name before it sells it.</summary>
    /// <param name="name">The wanted name.</param>
    /// <param name="currentName">The current name.</param>
    /// <param name="isValid">Whether the name is allowed.</param>
    /// <param name="isAvailable">Whether the name is free.</param>
    /// <returns>The task.</returns>
    [TestCase("Hunter2", "Hunter", true, true)]
    [TestCase("HUNTER", "Hunter", true, true)]
    [TestCase("Hunter", "Hunter", true, false)]
    [TestCase("elf", "Hunter", true, false)]
    [TestCase("Elf", null, true, false)]
    [TestCase("a b", "Hunter", false, true)]
    public async Task AvailabilityAsync(string name, string? currentName, bool isValid, bool isAvailable)
    {
        var result = await this._readOperations.CheckCharacterNameAsync(name, currentName, CancellationToken.None).ConfigureAwait(false);

        Assert.That((bool?)result["valid"], Is.EqualTo(isValid));
        Assert.That((bool?)result["available"], Is.EqualTo(isAvailable));
    }

    /// <summary>The guilds are ordered by score, members and name, and a renamed master appears with the new name.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task GuildListAsync()
    {
        using (var context = this._persistence.CreateNewGuildContext())
        {
            var small = CreateGuild(context, "Small", 0, (this._elfId, GuildPosition.GuildMaster));
            CreateGuild(context, "Winner", 5);
            var big = CreateGuild(context, "Big", 0, (this._hunterId, GuildPosition.GuildMaster), (Guid.NewGuid(), GuildPosition.NormalMember));
            CreateGuild(context, "Alone", 0, (Guid.NewGuid(), GuildPosition.NormalMember));
            small.AllianceGuild = big;
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        await this.RenameAsync("Hunter", "Hunter2").ConfigureAwait(false);
        var operations = new GuildReadOperations(this._persistence);

        var result = await operations.RankingAsync(100, CancellationToken.None).ConfigureAwait(false);

        var entries = result["entries"]!.AsArray();
        Assert.That(entries.Select(e => (string?)e!["name"]), Is.EqualTo(new[] { "Winner", "Big", "Alone", "Small" }));
        Assert.That(entries.Select(e => (int?)e!["members"]), Is.EqualTo(new[] { 0, 2, 1, 1 }));
        Assert.That(entries.Select(e => (string?)e!["master"]), Is.EqualTo(new[] { null, "Hunter2", null, "Elf" }));
        Assert.That(entries.Select(e => (string?)e!["alliance"]), Is.EqualTo(new[] { null, "Big", null, "Big" }));
        Assert.That((int?)entries[0]!["score"], Is.EqualTo(5));

        var limited = await operations.RankingAsync(2, CancellationToken.None).ConfigureAwait(false);
        Assert.That(limited["entries"]!.AsArray(), Has.Count.EqualTo(2));
        Assert.That((int?)limited["total"], Is.EqualTo(4));
    }

    private static DataModel.Entities.Guild CreateGuild(IGuildServerContext context, string name, int score, params (Guid CharacterId, GuildPosition Position)[] members)
    {
        var guild = context.CreateNew<DataModel.Entities.Guild>();
        guild.Name = name;
        guild.Score = score;
        foreach (var (characterId, position) in members)
        {
            var member = context.CreateNew<GuildMember>();
            member.Id = characterId;
            member.GuildId = guild.GetId();
            member.Status = position;
            guild.Members.Add(member);
        }

        return guild;
    }

    private ValueTask<System.Text.Json.Nodes.JsonObject> RenameAsync(string characterName, string newName)
        => this._controller.RenameAsync(new DonationRenameRequest("donor", characterName, newName, "OLD-TEST"), CancellationToken.None);

    private async ValueTask<string[]> GetNamesAsync(string loginName)
    {
        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        return (await context.GetAccountByLoginNameAsync(loginName).ConfigureAwait(false))!.Characters.Select(c => c.Name).ToArray();
    }

    private async ValueTask<string?> GetLinkedNameAsync(string loginName)
    {
        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        var account = await context.GetAccountByLoginNameAsync(loginName).ConfigureAwait(false);
        return (await context.GetAccountExternalLinkAsync(account!.GetId(), AccountLinkService.DiscordProvider).ConfigureAwait(false))?.CharacterName;
    }
}
