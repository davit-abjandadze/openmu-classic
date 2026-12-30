// <copyright file="AutoStatChatCommandPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns.ChatCommands;

using System.Globalization;
using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.PlayerActions.Character;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// A chat command plugin with which players choose the percentages by which their level up points are spent
/// automatically: at once, with every new level and after every reset.
/// </summary>
[Guid("8E6B1D74-3C2F-4A95-9D08-71F5A2C6E43B")]
[PlugIn]
[Display(Name = nameof(PlugInResources.AutoStatChatCommandPlugIn_Name), Description = nameof(PlugInResources.AutoStatChatCommandPlugIn_Description), ResourceType = typeof(PlugInResources))]
[ChatCommandHelp(Command, typeof(Arguments), CharacterStatus.Normal)]
public class AutoStatChatCommandPlugIn : ChatCommandPlugInBase<AutoStatChatCommandPlugIn.Arguments>
{
    private const string Command = "/autostat";

    private const string OffArgument = "off";

    /// <inheritdoc />
    public override string Key => Command;

    /// <inheritdoc />
    public override CharacterStatus MinCharacterStatusRequirement => CharacterStatus.Normal;

    /// <inheritdoc />
    protected override async ValueTask DoHandleCommandAsync(Player player, Arguments arguments)
    {
        if (player.SelectedCharacter is not { CharacterClass: { } characterClass } character)
        {
            return;
        }

        // An empty value comes from two spaces in a row, a missing one means 0 %.
        var values = new[] { arguments.Strength, arguments.Agility, arguments.Vitality, arguments.Energy, arguments.Leadership }
            .Where(value => value != string.Empty)
            .ToList();
        if (values.All(value => value is null))
        {
            await ShowStateAsync(player).ConfigureAwait(false);
            return;
        }

        if (string.Equals(values[0], OffArgument, StringComparison.OrdinalIgnoreCase))
        {
            character.AutoStatPercentages = null;
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.AutoStatDisabled)).ConfigureAwait(false);
            return;
        }

        var numbers = new List<int>();
        foreach (var value in values)
        {
            var number = 0;
            if (value is not null && !int.TryParse(value.TrimEnd('%'), NumberStyles.None, CultureInfo.InvariantCulture, out number))
            {
                await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.AutoStatCommandUsage), Command).ConfigureAwait(false);
                return;
            }

            numbers.Add(number);
        }

        if (AutoStatPercentages.Create(numbers) is not { } percentages)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.AutoStatWrongSum), numbers.Sum(number => (long)number)).ConfigureAwait(false);
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.AutoStatCommandUsage), Command).ConfigureAwait(false);
            return;
        }

        if (percentages.Weights.Any(weight => characterClass.GetStatAttribute(weight.Stat) is not { IncreasableByPlayer: true }))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.CharacterHasNoStatAttribute), "cmd").ConfigureAwait(false);
            return;
        }

        if (player.CurrentMiniGame is not null && character.LevelUpPoints > 0)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.AddingMultiplePointsWhileMiniGameNotAllowed)).ConfigureAwait(false);
            return;
        }

        character.AutoStatPercentages = percentages.ToSavedValue();
        var spentPoints = await AutoStatAction.SpendAndShowAsync(player, character.LevelUpPoints).ConfigureAwait(false);
        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.AutoStatEnabled), percentages).ConfigureAwait(false);
        if (spentPoints > 0)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.AutoStatPointsSpent), spentPoints).ConfigureAwait(false);
        }
    }

    private static async ValueTask ShowStateAsync(Player player)
    {
        if (AutoStatPercentages.Parse(player.SelectedCharacter!.AutoStatPercentages) is { } percentages)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.AutoStatEnabled), percentages).ConfigureAwait(false);
        }
        else
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.AutoStatDisabled)).ConfigureAwait(false);
        }

        await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.AutoStatCommandUsage), Command).ConfigureAwait(false);
    }

    /// <summary>
    /// Arguments for this command.
    /// </summary>
    public class Arguments : ArgumentsBase
    {
        /// <summary>
        /// Gets or sets the percentage of the strength, or "off" to spend the points by hand again.
        /// </summary>
        [Argument("str", false)]
        public string? Strength { get; set; }

        /// <summary>
        /// Gets or sets the percentage of the agility.
        /// </summary>
        [Argument("agi", false)]
        public string? Agility { get; set; }

        /// <summary>
        /// Gets or sets the percentage of the vitality.
        /// </summary>
        [Argument("vit", false)]
        public string? Vitality { get; set; }

        /// <summary>
        /// Gets or sets the percentage of the energy.
        /// </summary>
        [Argument("ene", false)]
        public string? Energy { get; set; }

        /// <summary>
        /// Gets or sets the percentage of the leadership.
        /// </summary>
        [Argument("cmd", false)]
        public string? Leadership { get; set; }
    }
}
