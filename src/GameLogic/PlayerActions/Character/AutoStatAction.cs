// <copyright file="AutoStatAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Character;

using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.GameLogic.Bots;
using MUnique.OpenMU.GameLogic.Views.Character;

/// <summary>
/// Spends level up points on the stats by the percentages which the player has chosen,
/// see <see cref="DataModel.Entities.Character.AutoStatPercentages"/>.
/// </summary>
public static class AutoStatAction
{
    /// <summary>
    /// Spends points and shows the increased stats to the player.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="points">The number of points which should be spent at most.</param>
    /// <returns>The number of spent points.</returns>
    public static async ValueTask<int> SpendAndShowAsync(Player player, int points)
    {
        var increases = Spend(player, points);
        foreach (var (stat, amount) in increases)
        {
            await player.InvokeViewPlugInAsync<IStatIncreaseResultPlugIn>(p => p.StatIncreaseResultAsync(stat, amount)).ConfigureAwait(false);
        }

        return increases.Sum(increase => increase.Amount);
    }

    /// <summary>
    /// Spends points without showing it to the player, e.g. because all stats are sent afterwards.
    /// The invested points of all stats approach the percentages. So it makes no difference, if the
    /// points are spent at once after a reset, or a few with every level.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="points">The number of points which should be spent at most.</param>
    /// <returns>The increased stats. It's empty, if the player spends the points on their own.</returns>
    public static IReadOnlyList<(AttributeDefinition Stat, ushort Amount)> Spend(Player player, int points)
    {
        if (player.Attributes is not { } attributes
            || player.SelectedCharacter is not { CharacterClass: { } characterClass } character
            || AutoStatPercentages.Parse(character.AutoStatPercentages) is not { } percentages)
        {
            return [];
        }

        // The amounts are sent as 16 bit numbers. More points than that remain for the next time.
        points = Math.Min(Math.Min(points, character.LevelUpPoints), ushort.MaxValue);
        var increases = BotProgression.SplitPoints(points, percentages.Weights, GetCapacity, GetInvestedPoints)
            .Select(increase => (increase.Stat, Amount: (ushort)increase.Amount))
            .ToList();
        foreach (var (stat, amount) in increases)
        {
            attributes[stat] += amount;
            character.LevelUpPoints -= amount;
        }

        return increases;

        long GetCapacity(AttributeDefinition stat)
        {
            if (characterClass.GetStatAttribute(stat) is not { IncreasableByPlayer: true } statAttribute)
            {
                return 0;
            }

            return statAttribute.Attribute?.MaximumValue is { } maximum ? (long)maximum - (long)attributes[stat] : long.MaxValue;
        }

        long GetInvestedPoints(AttributeDefinition stat)
            => (long)attributes[stat] - (long)(characterClass.GetStatAttribute(stat)?.BaseValue ?? 0);
    }
}
