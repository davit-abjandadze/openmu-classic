// <copyright file="AutoStatTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MiniGames;
using MUnique.OpenMU.GameLogic.PlayerActions.Character;
using MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;
using MUnique.OpenMU.GameLogic.Resets;
using MUnique.OpenMU.GameLogic.Views.Character;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests for the automatic spending of the level up points, see <see cref="AutoStatChatCommandPlugIn"/> and <see cref="AutoStatAction"/>.
/// The class of the test character starts with 28 strength, 20 agility, 25 vitality and 10 energy.
/// </summary>
[TestFixture]
public class AutoStatTest
{
    /// <summary>
    /// Tests that the command saves the percentages, spends the free points at once and shows the new stats to the player.
    /// </summary>
    [Test]
    public async Task CommandSpendsFreePointsAsync()
    {
        var player = await CreatePlayerAsync(1000).ConfigureAwait(false);

        await ExecuteAsync(player, "/autostat 50 30 20 0").ConfigureAwait(false);

        Assert.That(player.SelectedCharacter!.AutoStatPercentages, Is.EqualTo("50 30 20 0 0"));
        AssertInvested(player, 500, 300, 200, 0, freePoints: 0);
        var view = Mock.Get(player.ViewPlugIns.GetPlugIn<IStatIncreaseResultPlugIn>()!);
        view.Verify(v => v.StatIncreaseResultAsync(Stats.BaseStrength, 500), Times.Once());
        view.Verify(v => v.StatIncreaseResultAsync(Stats.BaseAgility, 300), Times.Once());
        view.Verify(v => v.StatIncreaseResultAsync(Stats.BaseVitality, 200), Times.Once());
        view.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Tests the ways to write the percentages.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="saved">The expected saved value.</param>
    [TestCase("/autostat 50 30 20 0", "50 30 20 0 0")]
    [TestCase("/autostat 50 30 20", "50 30 20 0 0")]
    [TestCase("/autostat 100", "100 0 0 0 0")]
    [TestCase("/autostat 50%  30% 20%", "50 30 20 0 0")]
    [TestCase("/autostat ene=60 agi=40", "0 40 0 60 0")]
    [TestCase("/autostat 0 0 0 100 0", "0 0 0 100 0")]
    public async Task PercentagesAreReadAsync(string command, string saved)
    {
        var player = await CreatePlayerAsync(0).ConfigureAwait(false);

        await ExecuteAsync(player, command).ConfigureAwait(false);

        Assert.That(player.SelectedCharacter!.AutoStatPercentages, Is.EqualTo(saved));
    }

    /// <summary>
    /// Tests that a wrong command changes nothing: neither the points, nor the percentages which were chosen before.
    /// </summary>
    /// <param name="command">The command.</param>
    [TestCase("/autostat")]
    [TestCase("/autostat 50 30 10 0")]
    [TestCase("/autostat 60 60 0 0")]
    [TestCase("/autostat 500 300 100 0")]
    [TestCase("/autostat 150 -50 0 0")]
    [TestCase("/autostat a b c d")]
    [TestCase("/autostat 99999999999 0 0 0")]
    [TestCase("/autostat 2147483647 2147483647 102 0")]
    [TestCase("/autostat 50 30 10 0 10", Description = "The class has no leadership.")]
    public async Task WrongCommandChangesNothingAsync(string command)
    {
        var player = await CreatePlayerAsync(1000).ConfigureAwait(false);
        player.SelectedCharacter!.AutoStatPercentages = "0 0 0 100 0";

        await ExecuteAsync(player, command).ConfigureAwait(false);

        Assert.That(player.SelectedCharacter.AutoStatPercentages, Is.EqualTo("0 0 0 100 0"));
        AssertInvested(player, 0, 0, 0, 0, freePoints: 1000);
    }

    /// <summary>
    /// Tests that the player spends the points by hand again after switching it off.
    /// </summary>
    [Test]
    public async Task CommandSwitchesOffAsync()
    {
        var player = await CreatePlayerAsync(1000).ConfigureAwait(false);
        player.SelectedCharacter!.AutoStatPercentages = "50 30 20 0 0";

        await ExecuteAsync(player, "/autostat OFF").ConfigureAwait(false);
        await LevelUpAsync(player).ConfigureAwait(false);

        Assert.That(player.SelectedCharacter.AutoStatPercentages, Is.Null);
        AssertInvested(player, 0, 0, 0, 0, freePoints: 1005);
    }

    /// <summary>
    /// Tests that many points can't be added at once during an event, like with the command <c>/add</c>.
    /// </summary>
    [Test]
    public async Task CommandDoesNotSpendPointsDuringMiniGameAsync()
    {
        var player = await CreatePlayerAsync(1000).ConfigureAwait(false);
        player.CurrentMiniGame = (MiniGameContext)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(MiniGameContext));

        await ExecuteAsync(player, "/autostat 50 30 20 0").ConfigureAwait(false);

        Assert.That(player.SelectedCharacter!.AutoStatPercentages, Is.Null);
        AssertInvested(player, 0, 0, 0, 0, freePoints: 1000);
    }

    /// <summary>
    /// Tests that the points of every new level are spent, that the stats reach the percentages although a level has just
    /// a few points, and that points which the player kept before stay free.
    /// </summary>
    [Test]
    public async Task LevelUpSpendsItsPointsAsync()
    {
        var player = await CreatePlayerAsync(7).ConfigureAwait(false);
        player.SelectedCharacter!.AutoStatPercentages = "50 30 20 0 0";

        await LevelUpAsync(player).ConfigureAwait(false);

        Assert.That(Invested(player).Sum(), Is.EqualTo(5));
        Assert.That(player.SelectedCharacter.LevelUpPoints, Is.EqualTo(7));

        for (var i = 0; i < 39; i++)
        {
            await LevelUpAsync(player).ConfigureAwait(false);
        }

        AssertInvested(player, 100, 60, 40, 0, freePoints: 7);
    }

    /// <summary>
    /// Tests that the points stay free without the command.
    /// </summary>
    /// <param name="saved">The saved value; an invalid one counts like none.</param>
    [TestCase(null)]
    [TestCase("")]
    [TestCase("50 30")]
    [TestCase("something")]
    [TestCase("20 20 20 20 20 0")]
    public async Task PointsStayFreeWithoutPercentagesAsync(string? saved)
    {
        var player = await CreatePlayerAsync(0).ConfigureAwait(false);
        player.SelectedCharacter!.AutoStatPercentages = saved;

        await LevelUpAsync(player).ConfigureAwait(false);
        await ResetAsync(player).ConfigureAwait(false);

        AssertInvested(player, 0, 0, 0, 0, freePoints: 800);
    }

    /// <summary>
    /// Tests that every reset spends all points by the percentages, whatever the stats were before.
    /// </summary>
    [Test]
    public async Task ResetSpendsAllPointsAsync()
    {
        var player = await CreatePlayerAsync(300).ConfigureAwait(false);
        player.Attributes![Stats.BaseEnergy] = 5000;
        player.SelectedCharacter!.AutoStatPercentages = "50 30 20 0 0";

        await ResetAsync(player).ConfigureAwait(false);

        Assert.That((int)player.Attributes[Stats.Resets], Is.EqualTo(1));
        AssertInvested(player, 400, 240, 160, 0, freePoints: 0);

        await ResetAsync(player).ConfigureAwait(false);

        Assert.That((int)player.Attributes[Stats.Resets], Is.EqualTo(2));
        AssertInvested(player, 800, 480, 320, 0, freePoints: 0);
        Assert.That(player.SelectedCharacter.AutoStatPercentages, Is.EqualTo("50 30 20 0 0"));
    }

    private static ValueTask ExecuteAsync(Player player, string command) => new AutoStatChatCommandPlugIn().HandleCommandAsync(player, command);

    private static async ValueTask LevelUpAsync(Player player)
    {
        var level = player.Level;
        var experience = player.GameContext.ExperienceTable[level + 1] - player.SelectedCharacter!.Experience + 1;
        await player.AddExperienceAsync((int)experience, null).ConfigureAwait(false);
        Assert.That(player.Level, Is.EqualTo(level + 1));
    }

    private static async ValueTask ResetAsync(Player player)
    {
        if (player.GameContext.FeaturePlugIns.GetPlugIn<ResetFeaturePlugIn>() is null)
        {
            var configuration = new ResetConfiguration
            {
                RequiredLevel = 1,
                LevelAfterReset = 1,
                RequiredMoney = 0,
                PointsTiers = [new() { MinimumResetCount = 1, PointsGranted = 800 }],
                MoveHome = false,
                LogOut = false,
                ResetStats = true,
                ReplacePointsPerReset = true,
            };
            player.GameContext.FeaturePlugIns.AddPlugIn(new ResetFeaturePlugIn { Configuration = configuration }, true);
        }

        await new ResetCharacterAction(player).ResetCharacterAsync().ConfigureAwait(false);
    }

    private static int[] Invested(Player player)
        =>
        [
            (int)player.Attributes![Stats.BaseStrength] - 28,
            (int)player.Attributes[Stats.BaseAgility] - 20,
            (int)player.Attributes[Stats.BaseVitality] - 25,
            (int)player.Attributes[Stats.BaseEnergy] - 10,
        ];

    private static void AssertInvested(Player player, int strength, int agility, int vitality, int energy, int freePoints)
    {
        Assert.That(Invested(player), Is.EqualTo(new[] { strength, agility, vitality, energy }));
        Assert.That(player.SelectedCharacter!.LevelUpPoints, Is.EqualTo(freePoints));
    }

    private static async ValueTask<Player> CreatePlayerAsync(int freePoints)
    {
        var gameConfiguration = PlayerTestHelper.CreateGameConfiguration();
        gameConfiguration.MaximumLevel = 400;
        gameConfiguration.PreventExperienceOverflow = true;
        var mapInitializer = new MapInitializer(gameConfiguration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var gameContext = new GameContext(gameConfiguration, new InMemoryPersistenceContextProvider(), mapInitializer, new NullLoggerFactory(), new PlugInManager(null, new NullLoggerFactory(), null, null), NullDropGenerator.Instance, new ConfigurationChangeMediator());
        mapInitializer.PlugInManager = gameContext.PlugInManager;
        mapInitializer.PathFinderPool = gameContext.PathFinderPool;
        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        player.Attributes![Stats.Level] = 1;
        player.Attributes.AddElement(new SimpleElement(5, AggregateType.AddRaw), Stats.PointsPerLevelUp);
        player.SelectedCharacter!.LevelUpPoints = freePoints;
        return player;
    }
}
