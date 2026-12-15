// <copyright file="PartyPersistencePlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.IO;
using System.Text.Json;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlugIns;

/// <summary>
/// Tests the <see cref="PartyPersistencePlugIn"/>, which keeps the parties over a restart of the game server.
/// </summary>
[TestFixture]
public class PartyPersistencePlugInTest
{
    private string _path = string.Empty;

    /// <summary>
    /// Sets up a fresh file path for each test.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._path = Path.Combine(Path.GetTempPath(), $"parties-test-{Guid.NewGuid():N}.json");
    }

    /// <summary>
    /// Deletes the file of the test.
    /// </summary>
    [TearDown]
    public void TearDown()
    {
        File.Delete(this._path);
    }

    /// <summary>
    /// Tests if a saved party is restored in a new game context with offline members in the same order,
    /// so that the party master stays the master, and if a member who enters the world again takes its place.
    /// </summary>
    [Test]
    public async ValueTask SavedPartyIsRestoredAndMemberRejoinsAsync()
    {
        var (_, members) = await CreatePartyAsync(GameContextTestHelper.CreateGameContext(), "Leader", "Second", "Third").ConfigureAwait(false);
        await PartyPersistencePlugIn.SaveAsync(members[0].GameContext, this._path).ConfigureAwait(false);

        var restartedContext = GameContextTestHelper.CreateGameContext();
        var restoredCount = await PartyPersistencePlugIn.RestoreAsync(restartedContext, this._path, TimeSpan.FromDays(1), includeOwnProcess: true).ConfigureAwait(false);

        Assert.That(restoredCount, Is.EqualTo(1));
        var party = restartedContext.PartyManager.GetParties().Single();
        Assert.That(party.PartyList.Select(m => m.Name), Is.EqualTo(new[] { "Leader", "Second", "Third" }));
        Assert.That(party.PartyList, Is.All.InstanceOf<OfflinePartyMember>());
        Assert.That(party.PartyList.Cast<OfflinePartyMember>().Select(m => m.CharacterId), Is.EqualTo(members.Select(m => m.SelectedCharacter!.Id)));
        Assert.That(party.PartyMaster!.Name, Is.EqualTo("Leader"));

        var returning = await PlayerTestHelper.CreatePlayerAsync(restartedContext).ConfigureAwait(false);
        returning.SelectedCharacter!.Name = "Second";
        returning.SelectedCharacter.Id = members[1].SelectedCharacter!.Id;
        await restartedContext.PartyManager.OnMemberReconnectedAsync(returning).ConfigureAwait(false);

        Assert.That(returning.Party, Is.SameAs(party));
        Assert.That(party.PartyList[1], Is.SameAs(returning));
    }

    /// <summary>
    /// Tests if a member who is already online when the parties are restored is put into the party directly.
    /// </summary>
    [Test]
    public async ValueTask OnlineMemberIsAddedDirectlyAsync()
    {
        var (_, members) = await CreatePartyAsync(GameContextTestHelper.CreateGameContext(), "Leader", "Second").ConfigureAwait(false);
        await PartyPersistencePlugIn.SaveAsync(members[0].GameContext, this._path).ConfigureAwait(false);

        var restartedContext = GameContextTestHelper.CreateGameContext();
        var online = await PlayerTestHelper.CreatePlayerAsync(restartedContext).ConfigureAwait(false);
        online.SelectedCharacter!.Name = "Leader";
        ((GameContext)restartedContext).PlayersByCharacterName.TryAdd("Leader", online);

        await PartyPersistencePlugIn.RestoreAsync(restartedContext, this._path, TimeSpan.FromDays(1), includeOwnProcess: true).ConfigureAwait(false);

        Assert.That(online.Party, Is.Not.Null);
        Assert.That(online.Party!.PartyMaster, Is.SameAs(online));
        Assert.That(online.Party.PartyList[1], Is.InstanceOf<OfflinePartyMember>());
    }

    /// <summary>
    /// Tests if parties which were saved longer ago than the maximum downtime are not restored.
    /// </summary>
    [Test]
    public async ValueTask OutdatedPartiesAreNotRestoredAsync()
    {
        var saved = new PartyPersistencePlugIn.SavedParties(
            DateTime.UtcNow.AddDays(-2),
            [[new PartyPersistencePlugIn.SavedMember(Guid.NewGuid(), "Leader"), new PartyPersistencePlugIn.SavedMember(Guid.NewGuid(), "Second")]],
            "other-process");
        await File.WriteAllTextAsync(this._path, JsonSerializer.Serialize(saved)).ConfigureAwait(false);
        var context = GameContextTestHelper.CreateGameContext();

        var restoredCount = await PartyPersistencePlugIn.RestoreAsync(context, this._path, TimeSpan.FromDays(1), includeOwnProcess: true).ConfigureAwait(false);

        Assert.That(restoredCount, Is.Zero);
        Assert.That(context.PartyManager.GetParties(), Is.Empty);
    }

    /// <summary>
    /// Tests if a party of which only one member is left, e.g. because the others joined another party, is not restored.
    /// </summary>
    [Test]
    public async ValueTask PartyWithSingleRemainingMemberIsNotRestoredAsync()
    {
        var saved = new PartyPersistencePlugIn.SavedParties(
            DateTime.UtcNow,
            [
                [new PartyPersistencePlugIn.SavedMember(Guid.NewGuid(), "A"), new PartyPersistencePlugIn.SavedMember(Guid.NewGuid(), "B")],
                [new PartyPersistencePlugIn.SavedMember(Guid.NewGuid(), "B"), new PartyPersistencePlugIn.SavedMember(Guid.NewGuid(), "C")],
            ],
            "other-process");
        await File.WriteAllTextAsync(this._path, JsonSerializer.Serialize(saved)).ConfigureAwait(false);
        var context = GameContextTestHelper.CreateGameContext();

        var restoredCount = await PartyPersistencePlugIn.RestoreAsync(context, this._path, TimeSpan.FromDays(1), includeOwnProcess: true).ConfigureAwait(false);

        Assert.That(restoredCount, Is.EqualTo(1));
        Assert.That(context.PartyManager.GetParties().Single().PartyList.Select(m => m.Name), Is.EqualTo(new[] { "A", "B" }));
    }

    /// <summary>
    /// Tests if the parties which were saved by the running process are not restored automatically,
    /// because they were saved by another game context of the same process.
    /// </summary>
    [Test]
    public async ValueTask PartiesOfOwnProcessAreNotRestoredAsync()
    {
        var (_, members) = await CreatePartyAsync(GameContextTestHelper.CreateGameContext(), "Leader", "Second").ConfigureAwait(false);
        await PartyPersistencePlugIn.SaveAsync(members[0].GameContext, this._path).ConfigureAwait(false);
        var context = GameContextTestHelper.CreateGameContext();

        var restoredCount = await PartyPersistencePlugIn.RestoreAsync(context, this._path, TimeSpan.FromDays(1)).ConfigureAwait(false);

        Assert.That(restoredCount, Is.Zero);
        Assert.That(context.PartyManager.GetParties(), Is.Empty);
    }

    private static async ValueTask<(Party Party, List<Player> Members)> CreatePartyAsync(IGameContext gameContext, params string[] names)
    {
        var party = gameContext.PartyManager.CreateParty();
        var members = new List<Player>();
        foreach (var name in names)
        {
            var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
            player.SelectedCharacter!.Name = name;
            player.SelectedCharacter.Id = Guid.NewGuid();
            await party.AddAsync(player).ConfigureAwait(false);
            members.Add(player);
        }

        return (party, members);
    }
}
