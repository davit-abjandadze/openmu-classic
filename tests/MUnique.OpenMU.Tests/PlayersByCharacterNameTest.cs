// <copyright file="PlayersByCharacterNameTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic;

/// <summary>
/// Tests the <see cref="GameContext.PlayersByCharacterName"/> while two characters are online whose names
/// only differ in the letter case, which could be created before such names were refused.
/// </summary>
[TestFixture]
public class PlayersByCharacterNameTest
{
    private const string FirstName = "Hero";
    private const string SecondName = "HERO";

    /// <summary>
    /// Tests that the character which leaves the world doesn't remove the entry of the other one.
    /// </summary>
    [Test]
    public async ValueTask LeavingTheWorldKeepsTheEntryOfTheOtherCharacterAsync()
    {
        var (gameContext, first, second) = await CreateOnlinePlayersAsync().ConfigureAwait(false);

        await second.SetSelectedCharacterAsync(null).ConfigureAwait(false);

        Assert.That(gameContext.GetPlayerByCharacterName(FirstName), Is.SameAs(first));
    }

    /// <summary>
    /// Tests that the player who disconnects doesn't remove the entry of the other one.
    /// </summary>
    [Test]
    public async ValueTask DisconnectingKeepsTheEntryOfTheOtherCharacterAsync()
    {
        var (gameContext, first, second) = await CreateOnlinePlayersAsync().ConfigureAwait(false);

        await gameContext.RemovePlayerAsync(second).ConfigureAwait(false);

        Assert.That(gameContext.GetPlayerByCharacterName(FirstName), Is.SameAs(first));
    }

    /// <summary>
    /// Tests that the character which leaves the world still removes its own entry.
    /// </summary>
    [Test]
    public async ValueTask LeavingTheWorldRemovesTheOwnEntryAsync()
    {
        var (gameContext, first, _) = await CreateOnlinePlayersAsync().ConfigureAwait(false);

        await first.SetSelectedCharacterAsync(null).ConfigureAwait(false);

        Assert.That(gameContext.GetPlayerByCharacterName(FirstName), Is.Null);
    }

    private static async ValueTask<(GameContext GameContext, Player First, Player Second)> CreateOnlinePlayersAsync()
    {
        var gameContext = (GameContext)GameContextTestHelper.CreateGameContext();
        var first = await CreateOnlinePlayerAsync(gameContext, FirstName).ConfigureAwait(false);
        var second = await CreateOnlinePlayerAsync(gameContext, SecondName).ConfigureAwait(false);
        Assert.That(gameContext.GetPlayerByCharacterName(SecondName), Is.SameAs(first), "The first one keeps the name in the index.");
        return (gameContext, first, second);
    }

    private static async ValueTask<Player> CreateOnlinePlayerAsync(GameContext gameContext, string name)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        player.SelectedCharacter!.Name = name;
        await gameContext.AddPlayerAsync(player).ConfigureAwait(false);

        // Usually happens when the player enters the world.
        gameContext.PlayersByCharacterName.TryAdd(name, player);
        return player;
    }
}
