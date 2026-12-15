// <copyright file="ClassicDarkLordLeftovers.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;

/// <summary>
/// Removes the leftovers of the Dark Lord, whose classes the classic server doesn't have:
/// <list type="bullet">
///   <item>The Crest of Monarch (Loch's Feather +1) doesn't drop in Icarus anymore. It only creates the Cape of Lord,
///     whose combination is removed, see <see cref="ClassicWingCraftings"/>.</item>
///   <item>The Spirit of the Dark Horse and the Dark Raven doesn't drop anymore and is inactive.</item>
///   <item>The Pet Trainer in Lorencia, who only creates the Dark Horse and the Dark Raven, is inactive.</item>
/// </list>
/// </summary>
/// <remarks>
/// The items of the Dark Lord are already inactive (see <see cref="ClassicContentRestriction"/>), but these drop groups,
/// the Spirit and the Pet Trainer aren't bound to a character class. The drop groups of the Crest of Monarch in the
/// Compensation Boxes stay, because they come from the Doppelganger, which the classic server doesn't have.
/// </remarks>
public static class ClassicDarkLordLeftovers
{
    /// <summary>
    /// The number of the Pet Trainer.
    /// </summary>
    internal const short PetTrainerNumber = 226;

    /// <summary>
    /// The group of the Spirit, which creates the Dark Horse (level 0) and the Dark Raven (level 1).
    /// </summary>
    internal const byte SpiritGroup = 13;

    /// <summary>
    /// The number of the Spirit.
    /// </summary>
    internal const short SpiritNumber = 31;

    private const short CrestOfMonarchDropGroupNumber = 2;

    /// <summary>
    /// Gets the identifier of the drop group of the Crest of Monarch in Icarus.
    /// </summary>
    internal static Guid CrestOfMonarchDropGroupId { get; } = GuidHelper.CreateGuid<DropItemGroup>(Version095d.Maps.Icarus.Number, CrestOfMonarchDropGroupNumber);

    /// <summary>
    /// Applies the removal. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="context">The persistence context.</param>
    /// <param name="gameConfiguration">The game configuration.</param>
    /// <returns>The task.</returns>
    public static async ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        foreach (var spirit in gameConfiguration.Items.Where(i => i.Group == SpiritGroup && i.Number == SpiritNumber))
        {
            spirit.IsActive = false;
        }

        foreach (var petTrainer in gameConfiguration.Monsters.Where(m => m.Number == PetTrainerNumber))
        {
            petTrainer.IsActive = false;
        }

        var dropGroups = gameConfiguration.DropItemGroups
            .Where(g => g.GetId() == CrestOfMonarchDropGroupId
                        || (g.PossibleItems.Count > 0 && g.PossibleItems.All(i => i.Group == SpiritGroup && i.Number == SpiritNumber)))
            .ToList();
        foreach (var dropGroup in dropGroups)
        {
            foreach (var map in gameConfiguration.Maps)
            {
                map.DropItemGroups.Remove(dropGroup);
            }

            foreach (var monster in gameConfiguration.Monsters)
            {
                monster.DropItemGroups.Remove(dropGroup);
            }

            gameConfiguration.DropItemGroups.Remove(dropGroup);
            await context.DeleteAsync(dropGroup).ConfigureAwait(false);
        }
    }
}
