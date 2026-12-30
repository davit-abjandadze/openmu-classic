// <copyright file="CharacterClassChange.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.AdminPanel.Operations;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Configuration.Quests;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Web.AdminPanel.API;

/// <summary>Turns an offline character into another class, see <see cref="AccountWriteOperations.ChangeDonationCharacterClassAsync"/>.</summary>
/// <remarks>
/// The level, the resets, the items and everything which was counted (medals, victories) stay. The stats start over with all
/// their points, and the finished class quests count for the same quests of the new class, so a Blade Knight becomes a Soul Master.
/// </remarks>
internal static class CharacterClassChange
{
    /// <summary>The group of the class quests, <c>QuestConstants.LegacyQuestGroup</c> of the game server.</summary>
    private const short ClassQuestGroup = 0;

    /// <summary>The skills with which a new character of a class starts; nothing in the game teaches them later.</summary>
    private static readonly Dictionary<byte, short[]> StartingSkills = new()
    {
        [0] = [17], // Dark Wizard: Energy Ball
        [4] = [44], // Dark Knight: Crescent Moon Slash
        [8] = [46], // Fairy Elf: Starfall
        [12] = [57, 73], // Magic Gladiator: Spiral Slash, Mana Rays
    };

    /// <summary>Changes the class of the character without saving it.</summary>
    /// <param name="context">The context which loaded the account.</param>
    /// <param name="config">The game configuration.</param>
    /// <param name="account">The offline account.</param>
    /// <param name="character">The character of the account.</param>
    /// <param name="classNumber">The number of the class, as at the creation of a character: without a class quest.</param>
    /// <returns>The class which the character has now.</returns>
    internal static async ValueTask<CharacterClass> ApplyAsync(IContext context, GameConfiguration config, Account account, Character character, byte classNumber)
    {
        var firstClass = config.CharacterClasses.FirstOrDefault(c => c.Number == classNumber);
        if (firstClass is not { IsActive: true, CanGetCreated: true }
            || (firstClass.CreationAllowedFlag > 0 && account.UnlockedCharacterClasses.All(c => c.Number != classNumber)))
        {
            throw Refuse("The account can't choose this class.");
        }

        var previousClass = character.CharacterClass ?? throw Refuse("The character has no class.");
        var family = GetFamily(firstClass).ToList();
        if (Contains(family, previousClass))
        {
            throw Refuse("The character already has this class.");
        }

        var questState = character.QuestStates.FirstOrDefault(s => s.Group == ClassQuestGroup);
        var finishedNumber = questState?.LastFinishedQuest?.Number ?? -1;
        var finishedQuests = config.Monsters.SelectMany(m => m.Quests)
            .Where(q => q.Group == ClassQuestGroup && q.QualifiedCharacter is { } qualified && Contains(family, qualified))
            .Where(q => q.Number <= finishedNumber || IsFinishedComboQuest(q, character))
            .OrderBy(q => q.Number)
            .ToList();
        var rewards = finishedQuests.SelectMany(q => q.Rewards).ToList();
        var newClass = rewards.Any(r => r.RewardType == QuestRewardType.CharacterEvolutionFirstToSecond) && firstClass.NextGenerationClass is { IsActive: true } promoted
            ? promoted
            : firstClass;

        if (character.Inventory?.Items.Any(i => i.ItemSlot <= InventoryConstants.LastEquippableItemSlotIndex && !Contains(i.Definition?.QualifiedCharacters, newClass)) is true)
        {
            throw Refuse("The character wears equipment which the new class can't wear.");
        }

        character.CharacterClass = newClass;
        ChangeStats(context, character, previousClass, newClass, rewards);
        await ChangeSkillsAsync(context, config, character, classNumber, rewards).ConfigureAwait(false);
        if (questState is not null)
        {
            // A class without quests (Magic Gladiator) keeps the last quest, for a later change to a class which has them.
            questState.LastFinishedQuest = finishedQuests.LastOrDefault() ?? questState.LastFinishedQuest;
            questState.ActiveQuest = null;
            questState.ClientActionPerformed = false;
            foreach (var requirement in questState.RequirementStates.ToList())
            {
                questState.RequirementStates.Remove(requirement);
                await context.DeleteAsync(requirement).ConfigureAwait(false);
            }
        }

        // They name skills and stats of the previous class.
        character.KeyConfiguration = CharacterInitialization.CreateDefaultKeyConfiguration();
        character.MuHelperConfiguration = null;
        character.AutoStatPercentages = null;
        return newClass;
    }

    private static AdminOperationException Refuse(string message) => new(message, AdminOperationErrorKind.InvalidInput);

    private static bool Contains(IEnumerable<CharacterClass>? classes, CharacterClass characterClass)
        => classes?.Any(c => c.Number == characterClass.Number) is true;

    private static IEnumerable<CharacterClass> GetFamily(CharacterClass firstClass)
    {
        for (var current = firstClass; current is not null; current = current.NextGenerationClass)
        {
            yield return current;
        }
    }

    /// <summary>The quest of the combo skill is only for knights, so the last quest of another class doesn't tell whether it was finished earlier.</summary>
    private static bool IsFinishedComboQuest(QuestDefinition quest, Character character)
        => quest.Rewards.Any(r => r.RewardType == QuestRewardType.Attribute && r.AttributeReward == Stats.IsSkillComboAvailable)
           && GetValue(character, Stats.IsSkillComboAvailable) > 0;

    private static float GetValue(Character character, AttributeDefinition? attribute)
        => character.Attributes.FirstOrDefault(a => a.Definition == attribute)?.Value ?? 0;

    private static void SetValue(IContext context, Character character, AttributeDefinition attribute, float value)
    {
        if (character.Attributes.FirstOrDefault(a => a.Definition == attribute) is { } existing)
        {
            existing.Value = value;
        }
        else
        {
            character.Attributes.Add(context.CreateNew<StatAttribute>(attribute, value));
        }
    }

    private static void ChangeStats(IContext context, Character character, CharacterClass previousClass, CharacterClass newClass, List<QuestReward> rewards)
    {
        var points = previousClass.StatAttributes
            .Where(s => s.IncreasableByPlayer)
            .DistinctBy(s => s.Attribute)
            .Sum(s => Math.Max(0, (int)GetValue(character, s.Attribute) - (int)s.BaseValue));

        // A Magic Gladiator gets more points per level. A reset gives all classes the same, so only the levels since then count.
        var previousPointsPerLevel = (int)GetValue(character, Stats.PointsPerLevelUp);
        foreach (var stat in newClass.StatAttributes.Where(s => s.Attribute is not null).DistinctBy(s => s.Attribute))
        {
            if (stat.Attribute == Stats.PointsPerLevelUp)
            {
                var fromQuests = rewards.Where(r => r.RewardType == QuestRewardType.Attribute && r.AttributeReward == Stats.PointsPerLevelUp).Sum(r => r.Value);
                SetValue(context, character, stat.Attribute!, stat.BaseValue + fromQuests);
            }
            else if (stat.IncreasableByPlayer || character.Attributes.All(a => a.Definition != stat.Attribute))
            {
                SetValue(context, character, stat.Attribute!, stat.BaseValue);
            }
            else
            {
                // The level, the resets, the medals and the like belong to the character, not to its class.
            }
        }

        var levels = Math.Max(0, (int)GetValue(character, Stats.Level) - 1);
        points += levels * ((int)GetValue(character, Stats.PointsPerLevelUp) - previousPointsPerLevel);
        character.LevelUpPoints = Math.Max(0, character.LevelUpPoints + points);
    }

    private static async ValueTask ChangeSkillsAsync(IContext context, GameConfiguration config, Character character, byte classNumber, List<QuestReward> rewards)
    {
        var newClass = character.CharacterClass!;
        foreach (var entry in character.LearnedSkills.Where(s => !Contains(s.Skill?.QualifiedCharacters, newClass)).ToList())
        {
            character.LearnedSkills.Remove(entry);
            await context.DeleteAsync(entry).ConfigureAwait(false);
        }

        var startingSkills = StartingSkills.GetValueOrDefault(classNumber, []);
        foreach (var skill in config.Skills.Where(s => startingSkills.Contains(s.Number))
                     .Concat(rewards.Where(r => r.RewardType == QuestRewardType.Skill).Select(r => r.SkillReward).OfType<Skill>())
                     .Where(s => Contains(s.QualifiedCharacters, newClass)))
        {
            if (character.LearnedSkills.All(s => s.Skill?.Number != skill.Number))
            {
                var entry = context.CreateNew<SkillEntry>();
                entry.Skill = skill;
                character.LearnedSkills.Add(entry);
            }
        }
    }
}
