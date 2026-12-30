// <copyright file="DonationClassChangeTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.Threading;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Quests;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.Web.AdminPanel.API;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests for another character class as a reward of the <see cref="DonationController"/>, with the data of the classic server.
/// </summary>
[TestFixture]
public class DonationClassChangeTests
{
    private const byte Wizard = 0;
    private const byte SoulMaster = 2;
    private const byte Knight = 4;
    private const byte BladeKnight = 6;
    private const byte Elf = 8;
    private const byte MuseElf = 10;
    private const byte Gladiator = 12;

    private InMemoryPersistenceContextProvider _persistence = null!;
    private GameConfiguration _configuration = null!;
    private DonationController _controller = null!;
    private Dictionary<string, byte> _online = null!;
    private string _login = null!;

    /// <summary>Creates the game data once for all tests.</summary>
    /// <returns>The task.</returns>
    [OneTimeSetUp]
    public async Task CreateGameDataAsync()
    {
        this._persistence = new InMemoryPersistenceContextProvider();
        await new ClassicDataInitialization(this._persistence, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);
        using var context = this._persistence.CreateNewContext();
        this._configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).First();
    }

    /// <summary>Sets up the donation API for a new account.</summary>
    [SetUp]
    public void Setup()
    {
        this._login = "d" + Guid.NewGuid().ToString("N")[..9];
        this._online = [];
        var login = new Mock<ILoginServer>();
        login.Setup(l => l.GetSnapshotAsync()).Returns(() => ValueTask.FromResult(this._online));
        var configurations = new Mock<IDataSource<GameConfiguration>>();
        configurations.Setup(c => c.GetOwnerAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(this._configuration);
        this._controller = new DonationController(new AccountWriteOperations(this._persistence, configurations.Object, login.Object, AdminOperationTestServices.CreateExecutor()));
    }

    /// <summary>The finished class quests decide the promotion, the points per level and the skills of quests; a Magic Gladiator has no quests.</summary>
    /// <param name="previous">The previous class.</param>
    /// <param name="lastQuest">The last finished class quest, or -1.</param>
    /// <param name="chosen">The chosen class.</param>
    /// <param name="expected">The class which the character gets.</param>
    /// <param name="expectedQuest">The last finished quest after the change, or -1.</param>
    /// <param name="pointsPerLevel">The points per level after the change.</param>
    /// <param name="skills">The skills after the change.</param>
    /// <returns>The task.</returns>
    [TestCase(Knight, -1, Wizard, Wizard, -1, 5, new short[] { 17 })]
    [TestCase(Knight, 0, Elf, Elf, 0, 5, new short[] { 46 })]
    [TestCase(BladeKnight, 1, Wizard, SoulMaster, 1, 5, new short[] { 17 })]
    [TestCase(BladeKnight, 2, Elf, MuseElf, 2, 6, new short[] { 46, 77 })]
    [TestCase(BladeKnight, 3, Elf, MuseElf, 2, 6, new short[] { 46, 77 })]
    [TestCase(BladeKnight, 3, Gladiator, Gladiator, 3, 7, new short[] { 41, 57, 73 })]
    [TestCase(SoulMaster, 2, Knight, BladeKnight, 2, 6, new short[] { 44 })]
    [TestCase(SoulMaster, 2, Gladiator, Gladiator, 2, 7, new short[] { 9, 17, 57, 73 })]
    [TestCase(Gladiator, -1, Knight, Knight, -1, 5, new short[] { 41, 44 })]
    [TestCase(Gladiator, -1, Wizard, Wizard, -1, 5, new short[] { 9, 17 })]
    public async Task ClassQuestsCountForTheNewClassAsync(byte previous, int lastQuest, byte chosen, byte expected, int expectedQuest, int pointsPerLevel, short[] skills)
    {
        await this.CreateCharacterAsync(previous, lastQuest).ConfigureAwait(false);

        var result = await this.ChangeAsync(chosen).ConfigureAwait(false);

        var character = await this.GetCharacterAsync().ConfigureAwait(false);
        Assert.That(character.CharacterClass!.Number, Is.EqualTo(expected));
        Assert.That((string?)result["characterClass"], Is.EqualTo(character.CharacterClass.Name.ToString()));
        Assert.That(character.QuestStates.SingleOrDefault()?.LastFinishedQuest?.Number ?? -1, Is.EqualTo(expectedQuest));
        Assert.That(Value(character, Stats.PointsPerLevelUp), Is.EqualTo(pointsPerLevel));
        Assert.That(character.LearnedSkills.Select(s => s.Skill!.Number), Is.EquivalentTo(skills));
    }

    /// <summary>All stat points can be spent again, and what belongs to the character stays.</summary>
    /// <param name="previous">The previous class.</param>
    /// <param name="chosen">The chosen class.</param>
    /// <param name="pointsForLevels">How many points more or less the new class gets for 349 levels.</param>
    /// <returns>The task.</returns>
    [TestCase(Knight, Elf, 0)]
    [TestCase(Knight, Gladiator, 698)]
    [TestCase(Gladiator, Wizard, -698)]
    public async Task StatsStartOverWithAllPointsAsync(byte previous, byte chosen, int pointsForLevels)
    {
        await this.CreateCharacterAsync(previous, -1).ConfigureAwait(false);

        await this.ChangeAsync(chosen).ConfigureAwait(false);

        var character = await this.GetCharacterAsync().ConfigureAwait(false);
        var newClass = character.CharacterClass!;
        foreach (var stat in newClass.StatAttributes.Where(s => s.IncreasableByPlayer))
        {
            Assert.That(Value(character, stat.Attribute!), Is.EqualTo(stat.BaseValue));
        }

        Assert.That(character.LevelUpPoints, Is.EqualTo(30 + 1000 + 500 + pointsForLevels));
        Assert.That(Value(character, Stats.Level), Is.EqualTo(350));
        Assert.That(Value(character, Stats.Resets), Is.EqualTo(3));
        Assert.That(character.Attributes.Select(a => a.Definition), Is.Unique);
        Assert.That(newClass.StatAttributes.Select(s => s.Attribute), Is.SubsetOf(character.Attributes.Select(a => a.Definition)));
        Assert.That(character.Inventory!.Items, Has.Count.EqualTo(1));
        Assert.That(character.MuHelperConfiguration, Is.Null);
        Assert.That(character.AutoStatPercentages, Is.Null);
        Assert.That(character.KeyConfiguration, Is.EqualTo(CharacterInitialization.CreateDefaultKeyConfiguration()));
    }

    /// <summary>Changing there and back gives no points, and a knight gets back what the quests gave, also the combo skill.</summary>
    /// <param name="other">The class between.</param>
    /// <returns>The task.</returns>
    [TestCase(Wizard)]
    [TestCase(Elf)]
    [TestCase(Gladiator)]
    public async Task ThereAndBackAsync(byte other)
    {
        await this.CreateCharacterAsync(BladeKnight, 3).ConfigureAwait(false);

        await this.ChangeAsync(other).ConfigureAwait(false);
        await this.ChangeAsync(Knight).ConfigureAwait(false);

        var character = await this.GetCharacterAsync().ConfigureAwait(false);
        Assert.That(character.CharacterClass!.Number, Is.EqualTo(BladeKnight));
        Assert.That(character.QuestStates.Single().LastFinishedQuest!.Number, Is.EqualTo(3));
        Assert.That(character.QuestStates.Single().LastFinishedQuest!.QualifiedCharacter!.Number, Is.EqualTo(BladeKnight));
        Assert.That(Value(character, Stats.IsSkillComboAvailable), Is.EqualTo(1));
        Assert.That(Value(character, Stats.PointsPerLevelUp), Is.EqualTo(6));
        Assert.That(character.LevelUpPoints, Is.EqualTo(30 + 1000 + 500));
    }

    /// <summary>A started quest is of the previous class, so it ends.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ActiveQuestEndsAsync()
    {
        await this.CreateCharacterAsync(SoulMaster, 1, c => c.QuestStates.Single().ActiveQuest = this.FindQuest(SoulMaster, 2)).ConfigureAwait(false);

        await this.ChangeAsync(Elf).ConfigureAwait(false);

        var state = (await this.GetCharacterAsync().ConfigureAwait(false)).QuestStates.Single();
        Assert.That(state.ActiveQuest, Is.Null);
        Assert.That(state.LastFinishedQuest, Is.EqualTo(this.FindQuest(Elf, 1)));
    }

    /// <summary>Only worn equipment which the new class can't wear is in the way.</summary>
    /// <param name="group">The item group.</param>
    /// <param name="number">The item number.</param>
    /// <param name="slot">The slot.</param>
    /// <param name="isRefused">Whether the change is refused.</param>
    /// <returns>The task.</returns>
    [TestCase(8, 1, 3, true)] // Dragon Armor
    [TestCase(8, 1, 12, false)]
    [TestCase(12, 2, 7, true)] // Wings of Satan
    [TestCase(13, 8, 10, false)] // Ring of Ice
    [TestCase(13, 3, 8, false)] // Horn of Dinorant
    public async Task WornEquipmentAsync(int group, int number, int slot, bool isRefused)
    {
        await this.CreateCharacterAsync(BladeKnight, 3, c => this.AddItem(c, group, number, slot)).ConfigureAwait(false);

        if (isRefused)
        {
            Assert.That(async () => await this.ChangeAsync(Elf).ConfigureAwait(false), Throws.InstanceOf<AdminOperationException>().With.Message.Contains("wears equipment"));
            await this.AssertUnchangedAsync(BladeKnight).ConfigureAwait(false);
        }
        else
        {
            await this.ChangeAsync(Elf).ConfigureAwait(false);
            var character = await this.GetCharacterAsync().ConfigureAwait(false);
            Assert.That(character.CharacterClass!.Number, Is.EqualTo(MuseElf));
            Assert.That(character.Inventory!.Items.Select(i => i.ItemSlot), Does.Contain((byte)slot));
        }
    }

    /// <summary>A refused change leaves everything as it was.</summary>
    /// <param name="classNumber">The chosen class: the own one, a promotion, one which nobody can create, or none.</param>
    /// <returns>The task.</returns>
    [TestCase(Knight)]
    [TestCase(BladeKnight)]
    [TestCase(SoulMaster)]
    [TestCase((byte)16)]
    [TestCase((byte)99)]
    public async Task RefusedClassChangesNothingAsync(byte classNumber)
    {
        await this.CreateCharacterAsync(BladeKnight, 3).ConfigureAwait(false);

        Assert.That(async () => await this.ChangeAsync(classNumber).ConfigureAwait(false), Throws.InstanceOf<AdminOperationException>());

        await this.AssertUnchangedAsync(BladeKnight).ConfigureAwait(false);
    }

    /// <summary>Nobody changes the character of another account, or one which is in the game, or gets a class which is locked for the account.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ForeignOnlineAndLockedAsync()
    {
        await this.CreateCharacterAsync(BladeKnight, 3, isUnlocked: false).ConfigureAwait(false);

        Assert.That(async () => await this.ChangeAsync(Elf, "somebody").ConfigureAwait(false), Throws.InstanceOf<AdminOperationException>().With.Message.EqualTo("Character not found."));
        Assert.That(async () => await this.ChangeAsync(Gladiator).ConfigureAwait(false), Throws.InstanceOf<AdminOperationException>().With.Message.Contains("can't choose"));
        this._online.Add(this._login, 0);
        Assert.That(async () => await this.ChangeAsync(Elf).ConfigureAwait(false), Throws.InstanceOf<AdminOperationException>().With.Message.Contains("online"));

        await this.AssertUnchangedAsync(BladeKnight).ConfigureAwait(false);
    }

    private static float Value(Character character, AttributeDefinition attribute)
        => character.Attributes.FirstOrDefault(a => a.Definition == attribute)?.Value ?? 0;

    private async ValueTask AssertUnchangedAsync(byte classNumber)
    {
        var character = await this.GetCharacterAsync().ConfigureAwait(false);
        Assert.That(character.CharacterClass!.Number, Is.EqualTo(classNumber));
        Assert.That(character.LevelUpPoints, Is.EqualTo(30));
        Assert.That(Value(character, Stats.BaseStrength), Is.EqualTo(1028));
        Assert.That(character.QuestStates.Single().LastFinishedQuest!.Number, Is.EqualTo(3));
        Assert.That(character.LearnedSkills.Select(s => s.Skill!.Number), Is.EquivalentTo(new short[] { 41, 43, 44 }));
        Assert.That(character.MuHelperConfiguration, Is.Not.Null);
    }

    private QuestDefinition FindQuest(byte classNumber, int number)
        => this._configuration.Monsters.SelectMany(m => m.Quests).Single(q => q.Group == 0 && q.Number == number && q.QualifiedCharacter?.Number is { } qualified && (qualified == classNumber || qualified == classNumber - 2));

    private void AddItem(Character character, int group, int number, int slot)
    {
        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        var item = context.CreateNew<Item>();
        item.Definition = this._configuration.Items.Single(i => i.Group == group && i.Number == number);
        item.ItemSlot = (byte)slot;
        character.Inventory!.Items.Add(item);
    }

    /// <summary>Creates a character of level 350 with 3 resets, 1500 spent and 30 free points, some skills and an item in its bag.</summary>
    private async ValueTask CreateCharacterAsync(byte classNumber, int lastQuest, Action<Character>? prepare = null, bool isUnlocked = true)
    {
        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        var account = context.CreateNew<Account>();
        account.LoginName = this._login;
        if (isUnlocked)
        {
            account.UnlockedCharacterClasses.Add(this._configuration.CharacterClasses.Single(c => c.Number == Gladiator));
        }

        var character = context.CreateNew<Character>();
        character.Name = this._login;
        account.Characters.Add(character);
        context.InitializeNewCharacter(character, this._configuration.CharacterClasses.Single(c => c.Number == classNumber));
        character.LevelUpPoints = 30;
        character.MuHelperConfiguration = [1, 2, 3];
        character.AutoStatPercentages = "50 50 0 0";
        character.KeyConfiguration = [9, 9, 9];
        character.Attributes.Single(a => a.Definition == Stats.Level).Value = 350;
        character.Attributes.Single(a => a.Definition == Stats.Resets).Value = 3;
        character.Attributes.Single(a => a.Definition == Stats.BaseStrength).Value += 1000;
        character.Attributes.Single(a => a.Definition == Stats.BaseVitality).Value += 500;
        short[] skills = classNumber switch
        {
            BladeKnight => [41, 43, 44],
            Knight => [44],
            Gladiator => [9, 41, 57, 73],
            _ => [9, 17],
        };
        foreach (var number in skills)
        {
            var entry = context.CreateNew<SkillEntry>();
            entry.Skill = this._configuration.Skills.Single(s => s.Number == number);
            character.LearnedSkills.Add(entry);
        }

        if (lastQuest >= 0)
        {
            var state = context.CreateNew<CharacterQuestState>();
            state.LastFinishedQuest = this.FindQuest(classNumber, lastQuest);
            character.QuestStates.Add(state);
        }

        if (lastQuest >= 2)
        {
            character.Attributes.Single(a => a.Definition == Stats.PointsPerLevelUp).Value++;
        }

        if (lastQuest == 3)
        {
            character.Attributes.Add(context.CreateNew<StatAttribute>(Stats.IsSkillComboAvailable, 1f));
        }

        this.AddItem(character, 14, 13, 20);
        prepare?.Invoke(character);
        await context.SaveChangesAsync().ConfigureAwait(false);
    }

    private ValueTask<System.Text.Json.Nodes.JsonObject> ChangeAsync(byte classNumber, string? login = null)
        => this._controller.ChangeClassAsync(new DonationClassChangeRequest(login ?? this._login, this._login, classNumber, "OLD-TEST"), CancellationToken.None);

    private async ValueTask<Character> GetCharacterAsync()
    {
        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        return (await context.GetAccountByLoginNameAsync(this._login).ConfigureAwait(false))!.Characters.Single();
    }
}
