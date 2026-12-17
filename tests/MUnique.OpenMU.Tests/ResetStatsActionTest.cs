// <copyright file="ResetStatsActionTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Resets;

/// <summary>
/// Tests for <see cref="ResetStatsAction"/>.
/// </summary>
[TestFixture]
public class ResetStatsActionTest
{
    /// <summary>
    /// Verifies that the stats go back to their base values and every invested point is given back,
    /// not only the points of one level, with the settings of the classic server (level 50, zen, move home, log out).
    /// </summary>
    [Test]
    public async Task ResetStatsGivesBackAllInvestedPointsAsync()
    {
        var player = await CreatePlayerInSafezoneAsync().ConfigureAwait(false);
        player.Attributes![Stats.Level] = 50;
        player.Money = 1_500_000_000;
        var character = player.SelectedCharacter!;
        character.LevelUpPoints = 7;
        var attributes = player.Attributes;
        player.Attributes[Stats.BaseStrength] = 515;
        player.Attributes[Stats.BaseAgility] = 2518;
        player.Attributes[Stats.BaseVitality] = 278;
        player.Attributes[Stats.BaseEnergy] = 1502;
        AddPlugIn(player, new StatResetConfiguration { RequiredLevel = 50, RequiredMoney = 1_000_000_000, MoveHome = true, LogOut = true });

        await new ResetStatsAction(player).ResetStatsAsync().ConfigureAwait(false);

        var invested = (515 - 28) + (2518 - 20) + (278 - 25) + (1502 - 10);
        Assert.That(character.LevelUpPoints, Is.EqualTo(7 + invested));
        Assert.That(attributes[Stats.BaseStrength], Is.EqualTo(28));
        Assert.That(attributes[Stats.BaseAgility], Is.EqualTo(20));
        Assert.That(attributes[Stats.BaseVitality], Is.EqualTo(25));
        Assert.That(attributes[Stats.BaseEnergy], Is.EqualTo(10));
        Assert.That(character.Inventory!.Money, Is.EqualTo(500_000_000));
        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.Authenticated), "back to the character selection");
    }

    /// <summary>
    /// Verifies that a second stat reset right after the first one gives nothing more.
    /// </summary>
    [Test]
    public async Task SecondResetStatsGivesNothingMoreAsync()
    {
        var player = await CreatePlayerInSafezoneAsync().ConfigureAwait(false);
        player.Attributes![Stats.Level] = 400;
        player.Money = 10;
        player.Attributes[Stats.BaseEnergy] = 1010;
        AddPlugIn(player, new StatResetConfiguration { RequiredLevel = 200, RequiredMoney = 0, MoveHome = false, LogOut = false });

        await new ResetStatsAction(player).ResetStatsAsync().ConfigureAwait(false);
        await new ResetStatsAction(player).ResetStatsAsync().ConfigureAwait(false);

        Assert.That(player.SelectedCharacter!.LevelUpPoints, Is.EqualTo(1000));
        Assert.That(player.Attributes[Stats.BaseEnergy], Is.EqualTo(10));
    }

    /// <summary>
    /// Verifies that nothing is reset or charged below the required level.
    /// </summary>
    [Test]
    public async Task NoResetStatsBelowRequiredLevelAsync()
    {
        var player = await CreatePlayerInSafezoneAsync().ConfigureAwait(false);
        player.Attributes![Stats.Level] = 49;
        player.Money = 1_500_000_000;
        player.Attributes[Stats.BaseEnergy] = 110;
        AddPlugIn(player, new StatResetConfiguration { RequiredLevel = 50, RequiredMoney = 1_000_000_000 });

        await new ResetStatsAction(player).ResetStatsAsync().ConfigureAwait(false);

        Assert.That(player.Attributes[Stats.BaseEnergy], Is.EqualTo(110));
        Assert.That(player.Money, Is.EqualTo(1_500_000_000));
    }

    private static void AddPlugIn(Player player, StatResetConfiguration configuration)
    {
        player.GameContext.FeaturePlugIns.AddPlugIn(new StatResetFeaturePlugIn { Configuration = configuration }, true);
    }

    private static async ValueTask<Player> CreatePlayerInSafezoneAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.CurrentMap!.Terrain.SafezoneMap[player.Position.X, player.Position.Y] = true;
        return player;
    }
}
