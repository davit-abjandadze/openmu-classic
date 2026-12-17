// <copyright file="ClassicPvpClassBalance.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.Persistence.Initialization.CharacterClasses;

/// <summary>
/// The damage factors of the <see cref="PvpClassBalancePlugIn"/> on the classic server, on top of the <see cref="ClassicClassBalance"/>.
/// </summary>
/// <remarks>
/// The factors were found with a simulation of real-time duels between bots of all classes, which fight with the actions
/// of the server: walking, attacks and skills, the Knight's combo, the Elf's Ice Arrow and Multi-Shot, the Wizard's Teleport,
/// buffs and healing potions. Each class got the stat points of the players on the live server and the items a player can get
/// at that stage: normal items up to the monster levels of the maps they can enter, the excellent items of Tarkan and Icarus,
/// and the excellent items of the Boxes of Kundun +3, +4 and +5 at higher resets. Each stage was simulated with three kinds of
/// items: normal items only, excellent items with one option (what drops and boxes give) and, from level 300 on, excellent
/// items with three options (the most the item exchange gives), +11 with luck and +16 option. The factors were adjusted until
/// every class won about half of its duels, on average over these kinds of items, at 0 resets and level 100, 200, 300 and 400,
/// and at level 400 with 1, 3, 5, 10, 15, 20, 30, 40 and 55 resets.
/// The stage is the level plus <see cref="LevelsPerReset"/> times the resets, which matches the stat points of a character.
/// <list type="bullet">
///   <item>The wizards hit far less than their defense allows at low levels, and the Dark Wizard has the least health. They need
///         more than three times the damage at level 100, twice the damage at level 400 and about 25 % more after resets.</item>
///   <item>The Magic Gladiator gets more stat points per level and per reset. His strength build hits too hard at every stage,
///         his energy build too softly after level 100.</item>
///   <item>The Elf is too strong without resets, mostly because of Ice Arrow.</item>
///   <item>The Knight's combo makes him a bit too strong at every stage.</item>
/// </list>
/// One factor per class and stage can't balance all kinds of items at once: with normal items the Elf and the strength
/// Magic Gladiator still win more and the Dark Wizard less, with three excellent options the Knight wins more and the Elf less.
/// </remarks>
public static class ClassicPvpClassBalance
{
    /// <summary>
    /// The levels which one reset counts as: a reset gives as many points (500) as 100 levels (5 per level).
    /// </summary>
    internal const int LevelsPerReset = 100;

    /// <summary>
    /// Creates the configuration of the <see cref="PvpClassBalancePlugIn"/>.
    /// </summary>
    /// <returns>The configuration.</returns>
    public static PvpClassBalanceConfiguration CreateConfiguration()
    {
        var configuration = new PvpClassBalanceConfiguration { LevelsPerReset = LevelsPerReset };
        foreach (var point in CreatePoints())
        {
            configuration.Points.Add(point);
        }

        return configuration;
    }

    private static IEnumerable<PvpClassBalancePoint> CreatePoints()
    {
        float[] knight = [0.99f, 0.81f, 0.89f, 0.75f, 0.90f, 0.97f, 0.98f, 0.93f, 0.94f, 0.88f, 0.86f, 0.86f, 0.89f];
        float[] wizard = [3.40f, 2.74f, 1.93f, 2.03f, 1.55f, 1.37f, 1.20f, 1.26f, 1.28f, 1.27f, 1.28f, 1.27f, 1.25f];
        float[] elf = [0.77f, 0.57f, 0.80f, 0.92f, 0.88f, 0.90f, 0.92f, 0.90f, 0.86f, 0.97f, 0.96f, 0.97f, 0.95f];
        float[] gladiatorPhysical = [0.48f, 0.55f, 0.59f, 0.64f, 0.69f, 0.70f, 0.67f, 0.76f, 0.80f, 0.76f, 0.77f, 0.78f, 0.77f];
        float[] gladiatorWizardry = [0.82f, 1.56f, 1.23f, 1.08f, 1.19f, 1.22f, 1.27f, 1.19f, 1.22f, 1.21f, 1.21f, 1.17f, 1.20f];
        int[] stages = [100, 200, 300, 400, 500, 700, 900, 1400, 1900, 2400, 3400, 4400, 5900];

        for (var i = 0; i < stages.Length; i++)
        {
            yield return Point(CharacterClassNumber.DarkKnight, stages[i], knight[i], knight[i]);
            yield return Point(CharacterClassNumber.DarkWizard, stages[i], wizard[i], wizard[i]);
            yield return Point(CharacterClassNumber.FairyElf, stages[i], elf[i], elf[i]);
            yield return Point(CharacterClassNumber.MagicGladiator, stages[i], gladiatorPhysical[i], gladiatorWizardry[i]);
        }
    }

    private static PvpClassBalancePoint Point(CharacterClassNumber characterClass, int stage, float physical, float wizardry) => new()
    {
        CharacterClass = (byte)characterClass,
        Stage = stage,
        PhysicalDamageFactor = physical,
        WizardryDamageFactor = wizardry,
    };
}
