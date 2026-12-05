// <copyright file="ClassicWingCraftings.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration.ItemCrafting;

/// <summary>
/// Restricts the wing combinations of the Chaos Goblin to the first and second wings
/// of Dark Wizard, Dark Knight, Fairy Elf and Magic Gladiator.
/// </summary>
/// <remarks>
/// The Season 6 combinations also create the wings of the Summoner (Wings of Curse, Wings of Despair) as random results,
/// the capes of the Dark Lord and the Rage Fighter, and the third wings. These items are inactive in the classic data,
/// which doesn't stop a combination from creating them.
/// </remarks>
public static class ClassicWingCraftings
{
    /// <summary>
    /// The wings which the first and second wing combinations create, chosen at random.
    /// </summary>
    internal static readonly IReadOnlySet<(byte Group, short Number)> CraftableWings = new HashSet<(byte Group, short Number)>
    {
        (12, 0), // Wings of Elf
        (12, 1), // Wings of Heaven
        (12, 2), // Wings of Satan
        (12, 3), // Wings of Spirits
        (12, 4), // Wings of Soul
        (12, 5), // Wings of Dragon
        (12, 6), // Wings of Darkness
    };

    /// <summary>
    /// The numbers of the combinations which create first or second wings. They keep only the <see cref="CraftableWings"/> as results.
    /// </summary>
    internal static readonly IReadOnlySet<byte> WingCraftingNumbers = new HashSet<byte>
    {
        7, // 2nd Level Wings
        11, // 1st Level Wings
    };

    /// <summary>
    /// The numbers of the combinations which are removed, because they only create wings of classes or levels which the classic server doesn't have.
    /// </summary>
    internal static readonly IReadOnlySet<byte> RemovedCraftingNumbers = new HashSet<byte>
    {
        24, // Cape of Lord/Fighter
        38, // 3rd Level Wings, Stage 1 (Feather of Condor)
        39, // 3rd Level Wings, Stage 2
    };

    /// <summary>
    /// Applies the restriction. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The persistence context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <returns>The task.</returns>
    public static async ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (gameConfiguration.Monsters.FirstOrDefault(m => m.NpcWindow == NpcWindow.ChaosMachine) is not { } chaosGoblin)
        {
            return;
        }

        foreach (var crafting in chaosGoblin.ItemCraftings.Where(c => RemovedCraftingNumbers.Contains(c.Number)).ToList())
        {
            chaosGoblin.ItemCraftings.Remove(crafting);
            await context.DeleteAsync(crafting).ConfigureAwait(false);
        }

        foreach (var settings in chaosGoblin.ItemCraftings
                     .Where(c => WingCraftingNumbers.Contains(c.Number))
                     .Select(c => c.SimpleCraftingSettings)
                     .OfType<SimpleCraftingSettings>())
        {
            foreach (var result in settings.ResultItems.Where(r => r.ItemDefinition is { } item && !CraftableWings.Contains((item.Group, item.Number))).ToList())
            {
                settings.ResultItems.Remove(result);
                await context.DeleteAsync(result).ConfigureAwait(false);
            }
        }
    }
}
