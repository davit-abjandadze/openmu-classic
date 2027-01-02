// <copyright file="BotPartyFormationTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests.Offline;

using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Bots;
using MUnique.OpenMU.GameLogic.Offline;

/// <summary>
/// Tests for <see cref="BotPartyComposer"/>: parties of different classes
/// with a limited level gap.
/// </summary>
[TestFixture]
public class BotPartyFormationTests
{
    private IGameContext _gameContext = null!;

    /// <summary>
    /// Sets up a fresh game context before each test.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._gameContext = GameContextTestHelper.CreateGameContext();
    }

    /// <summary>
    /// Tests that a party never has the same class twice, although there are two builds of it, and that its elf is a buffer.
    /// </summary>
    [Test]
    public async ValueTask PartiesHaveMixedClassesAsync()
    {
        var candidates = new[]
        {
            await this.CreateBotAsync("A", 8, 100).ConfigureAwait(false),
            await this.CreateBotAsync("B", 8, 100).ConfigureAwait(false),
            await this.CreateBotAsync("C", 8, 101).ConfigureAwait(false),
            await this.CreateBotAsync("D", 4, 102).ConfigureAwait(false),
            await this.CreateBotAsync("E", 4, 103).ConfigureAwait(false),
            await this.CreateBotAsync("F", 6, 104).ConfigureAwait(false),
            await this.CreateBotAsync("G", 0, 105).ConfigureAwait(false),
            await this.CreateBotAsync("H", 2, 106).ConfigureAwait(false),
            await this.CreateBotAsync("I", 12, 107).ConfigureAwait(false),
        };

        for (var i = 0; i < 30; i++)
        {
            var formation = BotPartyComposer.Compose(candidates);

            Assert.That(formation.Parties, Is.Not.Empty);
            Assert.That(formation.Parties.SelectMany(p => p), Is.Unique);
            foreach (var party in formation.Parties)
            {
                Assert.That(party, Has.Count.GreaterThanOrEqualTo(BotPartyPolicy.MinPartySize));
                Assert.That(party.Select(BotBuild.GetClassLine), Is.Unique);
                Assert.That(BotBuild.IsSupportElf(party[0]), Is.False, "a buffer doesn't lead others");
            }
        }
    }

    /// <summary>
    /// Tests that bots of one class don't form a party, but different classes do without a buffer, too.
    /// </summary>
    [Test]
    public async ValueTask OnlyDifferentClassesGroupUpAsync()
    {
        var knights = new[]
        {
            await this.CreateBotAsync("H", 4, 50).ConfigureAwait(false),
            await this.CreateBotAsync("I", 4, 51).ConfigureAwait(false),
            await this.CreateBotAsync("J", 6, 52).ConfigureAwait(false),
        };
        var wizard = await this.CreateBotAsync("K", 0, 53).ConfigureAwait(false);
        var mixed = 0;
        for (var i = 0; i < 50; i++)
        {
            Assert.That(BotPartyComposer.Compose(knights).Parties, Is.Empty);
            mixed += BotPartyComposer.Compose([.. knights, wizard]).Parties.Count;
        }

        Assert.That(mixed, Is.Positive);
    }

    /// <summary>
    /// Tests that a buffer without company waits, and that bots which can't get to each other don't form a party.
    /// </summary>
    [Test]
    public async ValueTask UnreachableCompanyIsNoCompanyAsync()
    {
        var candidates = new[]
        {
            await this.CreateBotAsync("A", 8, 5).ConfigureAwait(false),
            await this.CreateBotAsync("H", 4, 6).ConfigureAwait(false),
        };

        var formation = BotPartyComposer.Compose(candidates, (_, _) => false);
        Assert.That(formation.Parties, Is.Empty);
        Assert.That(formation.UnplacedBuffers, Is.EqualTo(new[] { candidates[0] }));

        formation = BotPartyComposer.Compose(candidates, (_, _) => true);
        Assert.That(formation.Parties.Single(), Is.EqualTo(new[] { candidates[1], candidates[0] }), "the knight leads");
    }

    /// <summary>
    /// Tests that party span never exceeds the level gap.
    /// </summary>
    [Test]
    public async ValueTask PartySpanNeverExceedsLevelGapAsync()
    {
        var candidates = new[]
        {
            await this.CreateBotAsync("A", 8, 30).ConfigureAwait(false),
            await this.CreateBotAsync("C", 8, 31).ConfigureAwait(false),
            await this.CreateBotAsync("H", 4, 35).ConfigureAwait(false),
            await this.CreateBotAsync("J", 4, 42).ConfigureAwait(false),
            await this.CreateBotAsync("L", 12, 47).ConfigureAwait(false),
            await this.CreateBotAsync("N", 12, 54).ConfigureAwait(false),
            await this.CreateBotAsync("P", 0, 60).ConfigureAwait(false),
            await this.CreateBotAsync("Q", 4, 200).ConfigureAwait(false),
            await this.CreateBotAsync("S", 0, 238).ConfigureAwait(false),
            await this.CreateBotAsync("T", 12, 245).ConfigureAwait(false),
        };

        for (var i = 0; i < 20; i++)
        {
            foreach (var party in BotPartyComposer.Compose(candidates).Parties)
            {
                var levels = party.Select(BotResetHandler.GetEffectiveLevel).ToList();
                Assert.That(levels.Max() - levels.Min(), Is.LessThanOrEqualTo(BotPartyPolicy.GetMaxLevelGap(levels.Min())));
            }
        }
    }

    private async ValueTask<OfflinePlayer> CreateBotAsync(string name, byte classNumber, int level)
    {
        var donor = await PlayerTestHelper.CreatePlayerAsync(this._gameContext).ConfigureAwait(false);
        var bot = new OfflinePlayer(this._gameContext) { Account = donor.Account };
        await bot.PlayerState.TryAdvanceToAsync(PlayerState.LoginScreen).ConfigureAwait(false);
        await bot.PlayerState.TryAdvanceToAsync(PlayerState.Authenticated).ConfigureAwait(false);
        await bot.PlayerState.TryAdvanceToAsync(PlayerState.CharacterSelection).ConfigureAwait(false);
        await bot.SetSelectedCharacterAsync(donor.SelectedCharacter!).ConfigureAwait(false);
        donor.SelectedCharacter!.Name = name;
        donor.SelectedCharacter.CharacterClass = new CharacterClass { Number = classNumber };
        bot.Attributes![Stats.Level] = level;
        return bot;
    }
}
