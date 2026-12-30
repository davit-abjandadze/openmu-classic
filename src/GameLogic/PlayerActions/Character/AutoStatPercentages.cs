// <copyright file="AutoStatPercentages.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Character;

using System.Globalization;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.GameLogic.Attributes;

/// <summary>
/// The percentages by which new level up points are spent on the stats, see <see cref="DataModel.Entities.Character.AutoStatPercentages"/>.
/// </summary>
public sealed class AutoStatPercentages
{
    /// <summary>
    /// What the percentages of all stats add up to.
    /// </summary>
    public const int Total = 100;

    private static readonly (string Name, AttributeDefinition Attribute)[] Stats =
    [
        ("STR", Attributes.Stats.BaseStrength),
        ("AGI", Attributes.Stats.BaseAgility),
        ("VIT", Attributes.Stats.BaseVitality),
        ("ENE", Attributes.Stats.BaseEnergy),
        ("CMD", Attributes.Stats.BaseLeadership),
    ];

    private readonly int[] _values;

    private AutoStatPercentages(int[] values)
    {
        this._values = values;
        this.Weights = Stats.Zip(values, (stat, value) => (stat.Attribute, value)).Where(weight => weight.value > 0).ToList();
    }

    /// <summary>
    /// Gets the stats which get points, with their percentages.
    /// </summary>
    public IReadOnlyList<(AttributeDefinition Stat, int Weight)> Weights { get; }

    /// <summary>
    /// Creates the percentages.
    /// </summary>
    /// <param name="values">The percentages of strength, agility, vitality, energy and leadership; missing ones are 0.</param>
    /// <returns>The percentages, or <see langword="null"/> if they aren't valid or don't add up to <see cref="Total"/>.</returns>
    public static AutoStatPercentages? Create(IReadOnlyCollection<int> values)
    {
        if (values.Count > Stats.Length || values.Any(value => value is < 0 or > Total) || values.Sum() != Total)
        {
            return null;
        }

        return new AutoStatPercentages(values.Concat(Enumerable.Repeat(0, Stats.Length - values.Count)).ToArray());
    }

    /// <summary>
    /// Reads the saved percentages of a character.
    /// </summary>
    /// <param name="savedValue">The saved value, see <see cref="ToSavedValue"/>.</param>
    /// <returns>The percentages, or <see langword="null"/> if the character has no (valid) ones.</returns>
    public static AutoStatPercentages? Parse(string? savedValue)
    {
        if (string.IsNullOrWhiteSpace(savedValue))
        {
            return null;
        }

        var values = new List<int>();
        foreach (var part in savedValue.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            {
                return null;
            }

            values.Add(value);
        }

        return Create(values);
    }

    /// <summary>
    /// Gets the value which is saved at the character.
    /// </summary>
    /// <returns>The value which is saved at the character.</returns>
    public string ToSavedValue() => string.Join(' ', this._values.Select(value => value.ToString(CultureInfo.InvariantCulture)));

    /// <inheritdoc />
    public override string ToString()
        => string.Join(", ", Stats.Zip(this._values).Where(pair => pair.Second > 0).Select(pair => $"{pair.First.Name} {pair.Second}%"));
}
