// <copyright file="CreateCharacterActionTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.PlayerActions.Character;
using CharacterClass = MUnique.OpenMU.Persistence.BasicModel.CharacterClass;

/// <summary>
/// Tests the <see cref="CreateCharacterAction"/>.
/// </summary>
[TestFixture]
public class CreateCharacterActionTest
{
    private const string ExistingName = "Hero";

    /// <summary>
    /// Tests that the name of an existing character can't be taken again, whatever the letter case is:
    /// names which only differ in it are the same name for the online players, whispers and commands.
    /// </summary>
    /// <param name="name">The name of the new character.</param>
    [TestCase("Hero")]
    [TestCase("HERO")]
    [TestCase("hero")]
    [TestCase("hEro")]
    public async ValueTask NameOfExistingCharacterIsRefusedIgnoringLetterCaseAsync(string name)
    {
        var (player, characterClass) = await CreatePlayerInCharacterSelectionAsync().ConfigureAwait(false);
        await AddCharacterOfAnotherAccountAsync(player, ExistingName).ConfigureAwait(false);

        await new CreateCharacterAction().CreateCharacterAsync(player, name, characterClass.Number).ConfigureAwait(false);

        Assert.That(player.Account!.Characters, Is.Empty);
    }

    /// <summary>
    /// Tests that a name which merely starts like the name of an existing character is created.
    /// </summary>
    [Test]
    public async ValueTask NameWhichIsNotTakenIsCreatedAsync()
    {
        var (player, characterClass) = await CreatePlayerInCharacterSelectionAsync().ConfigureAwait(false);
        await AddCharacterOfAnotherAccountAsync(player, ExistingName).ConfigureAwait(false);

        await new CreateCharacterAction().CreateCharacterAsync(player, "Heroes", characterClass.Number).ConfigureAwait(false);

        Assert.That(player.Account!.Characters.Select(c => c.Name), Is.EqualTo(new[] { "Heroes" }));
    }

    private static async ValueTask<(Player Player, CharacterClass CharacterClass)> CreatePlayerInCharacterSelectionAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        await player.SetSelectedCharacterAsync(null).ConfigureAwait(false);
        await player.PlayerState.TryAdvanceToAsync(PlayerState.CharacterSelection).ConfigureAwait(false);
        Mock.Get(player.Account!).Setup(a => a.Characters).Returns(new List<Character>());
        var characterClass = new CharacterClass
        {
            Number = 1,
            CanGetCreated = true,
            IsActive = true,
            HomeMap = player.GameContext.Configuration.Maps.Single(),
        };
        player.GameContext.Configuration.CharacterClasses.Add(characterClass);
        player.GameContext.Configuration.MaximumCharactersPerAccount = 5;
        return (player, characterClass);
    }

    private static async ValueTask AddCharacterOfAnotherAccountAsync(Player player, string name)
    {
        var account = player.PersistenceContext.CreateNew<Account>();
        account.LoginName = "other";
        var character = player.PersistenceContext.CreateNew<Character>();
        character.Name = name;
        account.Characters.Add(character);
        await player.PersistenceContext.SaveChangesAsync().ConfigureAwait(false);
    }
}
