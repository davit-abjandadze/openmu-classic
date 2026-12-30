// <copyright file="QuestRewardsInGameTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Quests;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlayerActions.Quests;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests that the rewards of the class quests of Sebina and Marlon take effect at once, without entering the game again.
/// </summary>
[TestFixture]
[NonParallelizable]
public class QuestRewardsInGameTest
{
    private const byte DarkWizard = 0;
    private const byte DarkKnight = 4;
    private const byte BladeKnight = 6;
    private const byte FairyElf = 8;

    private const short ScrollOfEmperor = 0;
    private const short TreasuresOfMu = 1;
    private const short HeroStatus = 2;
    private const short SecretOfDarkStone = 3;

    private const short Cyclone = 22;
    private const short TwistingSlash = 41;
    private const short DeathStab = 43;

    private GameConfiguration _configuration = null!;
    private IGameContext _gameContext = null!;

    /// <summary>Creates the classic data and a game context, once for all tests.</summary>
    /// <returns>The task.</returns>
    [OneTimeSetUp]
    public async Task CreateGameAsync()
    {
        var contextProvider = new InMemoryPersistenceContextProvider();
        await new ClassicDataInitialization(contextProvider, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);
        using var context = contextProvider.CreateNewContext();
        this._configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).Single();

        var mapInitializer = new MapInitializer(this._configuration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var plugInManager = new PlugInManager(this._configuration.PlugInConfigurations, NullLoggerFactory.Instance, null, null);
        plugInManager.DeactivatePlugIn<OlympiadPlugIn>(); // Its files are shared by all game contexts of the process.
        var gameContext = new GameContext(this._configuration, contextProvider, mapInitializer, NullLoggerFactory.Instance, plugInManager, NullDropGenerator.Instance, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;
        this._gameContext = gameContext;
    }

    /// <summary>
    /// A knight can use the combo as soon as Marlon's quest is done: when it logged in as Blade Knight,
    /// and when it became one since the last login, too.
    /// </summary>
    /// <param name="loginClass">The number of the class with which the character entered the game.</param>
    /// <param name="quests">The quests which it finishes before the one of the combo.</param>
    /// <returns>The task.</returns>
    [TestCase(BladeKnight, new[] { HeroStatus })]
    [TestCase(DarkKnight, new[] { ScrollOfEmperor, TreasuresOfMu, HeroStatus })]
    public async Task ComboWorksRightAfterQuestAsync(byte loginClass, short[] quests)
    {
        var player = await this.EnterGameAsync(loginClass).ConfigureAwait(false);
        foreach (var quest in quests)
        {
            await this.FinishQuestAsync(player, quest).ConfigureAwait(false);
        }

        Assert.That(player.ComboState, Is.Null, "combo before the quest");

        await this.FinishQuestAsync(player, SecretOfDarkStone).ConfigureAwait(false);

        Assert.That(player.ComboState, Is.Not.Null, "combo after the quest");
        Assert.That(await player.ComboState!.RegisterSkillAsync(this.GetSkill(Cyclone)).ConfigureAwait(false), Is.False);
        Assert.That(await player.ComboState.RegisterSkillAsync(this.GetSkill(DeathStab)).ConfigureAwait(false), Is.False);
        Assert.That(await player.ComboState.RegisterSkillAsync(this.GetSkill(TwistingSlash)).ConfigureAwait(false), Is.True);
    }

    /// <summary>A class change doesn't bring the combo by itself; it's the reward of Marlon's quest.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ClassChangeBringsNoComboAsync()
    {
        var player = await this.EnterGameAsync(DarkKnight).ConfigureAwait(false);
        await this.FinishQuestAsync(player, ScrollOfEmperor).ConfigureAwait(false);
        await this.FinishQuestAsync(player, TreasuresOfMu).ConfigureAwait(false);

        Assert.That(player.SelectedCharacter!.CharacterClass!.Number, Is.EqualTo(BladeKnight));
        Assert.That(player.ComboState, Is.Null);
    }

    /// <summary>
    /// After the class quests, a character which stayed in the game has the same attributes as after entering the game again.
    /// </summary>
    /// <param name="firstClass">The number of the class with which the character entered the game.</param>
    /// <param name="secondClass">The number of the class which it gets by the quests.</param>
    /// <param name="quests">The quests.</param>
    /// <returns>The task.</returns>
    [TestCase(DarkWizard, 2, new[] { ScrollOfEmperor, TreasuresOfMu })]
    [TestCase(DarkWizard, 2, new[] { ScrollOfEmperor, TreasuresOfMu, HeroStatus })]
    [TestCase(DarkKnight, 6, new[] { ScrollOfEmperor, TreasuresOfMu })]
    [TestCase(DarkKnight, 6, new[] { ScrollOfEmperor, TreasuresOfMu, HeroStatus, SecretOfDarkStone })]
    [TestCase(FairyElf, 10, new[] { ScrollOfEmperor, TreasuresOfMu })]
    [TestCase(FairyElf, 10, new[] { ScrollOfEmperor, TreasuresOfMu, HeroStatus })]
    public async Task AttributesEqualThoseOfNewLoginAsync(byte firstClass, byte secondClass, short[] quests)
    {
        var player = await this.EnterGameAsync(firstClass).ConfigureAwait(false);
        foreach (var quest in quests)
        {
            await this.FinishQuestAsync(player, quest).ConfigureAwait(false);
        }

        Assert.That(player.SelectedCharacter!.CharacterClass!.Number, Is.EqualTo(secondClass));
        var stayed = GetValues(player);
        var again = GetValues(await PlayerTestHelper.CreatePlayerAsync(this._gameContext, player.SelectedCharacter).ConfigureAwait(false));

        var differences = stayed.Keys.Union(again.Keys)
            .Where(key => Math.Abs(stayed.GetValueOrDefault(key) - again.GetValueOrDefault(key)) > 0.001f)
            .Select(key => $"{key}: {stayed.GetValueOrDefault(key)} in the game, {again.GetValueOrDefault(key)} after a new login")
            .ToList();
        Assert.That(differences, Is.Empty);
    }

    private static Dictionary<string, float> GetValues(Player player)
        => player.Attributes!.ToDictionary(a => $"{a.Definition.Designation} ({a.Definition.Id})", a => player.Attributes![a.Definition]);

    private Skill GetSkill(short number) => this._configuration.Skills.Single(s => s.Number == number);

    private async ValueTask<Player> EnterGameAsync(byte classNumber)
    {
        var characterClass = this._configuration.CharacterClasses.Single(c => c.Number == classNumber);
        var character = new BasicModel.Character
        {
            Id = Guid.NewGuid(),
            Name = "Quester",
            CharacterClass = characterClass,
            CurrentMap = this._configuration.Maps.Single(m => m.Number == 0),
            PositionX = 135,
            PositionY = 125,
            Inventory = new BasicModel.ItemStorage(),
        };
        foreach (var stat in characterClass.StatAttributes)
        {
            character.Attributes.Add(new BasicModel.StatAttribute(stat.Attribute!, stat.Attribute == Stats.Level ? 220 : stat.BaseValue));
        }

        return await PlayerTestHelper.CreatePlayerAsync(this._gameContext, character).ConfigureAwait(false);
    }

    private async ValueTask FinishQuestAsync(Player player, short number)
    {
        var character = player.SelectedCharacter!;
        var quest = this._configuration.Monsters.SelectMany(m => m.Quests)
            .Single(q => q.Group == 0 && q.Number == number && (q.QualifiedCharacter is null || Equals(q.QualifiedCharacter, character.CharacterClass)));
        foreach (var required in quest.RequiredItems)
        {
            var item = new BasicModel.Item { Definition = required.Item, Level = required.DropItemGroup?.ItemLevel ?? 0, Durability = 1 };
            Assert.That(await player.Inventory!.AddItemAsync(item).ConfigureAwait(false), Is.True, "room for the quest item");
        }

        var state = character.QuestStates.FirstOrDefault();
        if (state is null)
        {
            state = new BasicModel.CharacterQuestState { Group = 0 };
            character.QuestStates.Add(state);
        }

        state.ActiveQuest = quest;
        await new QuestCompletionAction().CompleteQuestAsync(player, 0, number).ConfigureAwait(false);
        Assert.That(state.LastFinishedQuest, Is.EqualTo(quest), $"quest {number} is finished");
    }
}
