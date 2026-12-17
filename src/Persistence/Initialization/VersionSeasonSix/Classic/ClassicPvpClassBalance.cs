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
/// of the server: walking, attacks and skills, the Knight's combo, the Elf's Ice Arrow, the Wizard's Teleport, buffs and
/// healing potions. Each class got the stat points of the players on the live server and the items a player can get at
/// that stage: normal items up to the monster levels of the maps they can enter, the excellent items of Tarkan and Icarus,
/// and the excellent items of the Boxes of Kundun +3, +4 and +5 at higher resets. The factors were adjusted until every
/// class won about half of its duels at 0 resets and level 100, 200, 300 and 400, and at level 400 with 5, 10, 20, 30 and 55 resets.
/// The stage is the level plus <see cref="LevelsPerReset"/> times the resets, which matches the stat points of a character.
/// <list type="bullet">
///   <item>The wizards hit far less than their defense allows at low levels, and the Dark Wizard has the least health. They need
///         about three times the damage at level 100, twice the damage at level 400 and about 15 % more after resets.</item>
///   <item>The Magic Gladiator gets more stat points per level and per reset. His strength build hits too hard without resets and
///         with the swords of the Box of Kundun +5, his energy build hits too softly after resets.</item>
///   <item>The Elf is too strong up to 10 resets, mostly because of Ice Arrow, and too weak with the bows of the Box of Kundun +5.</item>
///   <item>The Knight's combo makes him a bit too strong at many resets.</item>
/// </list>
///   <item>The Crystal of Multi-Shot (see <see cref="ClassicElfSkills"/>) makes the Elf a bit stronger around 10 resets, so its factor is lower there.</item>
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
        float[] knight = [1.00f, 0.90f, 1.05f, 1.00f, 1.02f, 0.95f, 0.92f, 0.87f, 0.87f];
        float[] wizard = [3.00f, 2.30f, 1.85f, 2.05f, 1.10f, 1.13f, 1.17f, 1.15f, 1.18f];
        float[] elf = [0.80f, 0.65f, 0.85f, 0.83f, 0.78f, 0.72f, 1.10f, 1.25f, 1.15f];
        float[] gladiatorPhysical = [0.48f, 0.57f, 0.61f, 0.60f, 0.87f, 1.05f, 0.73f, 0.70f, 0.72f];
        float[] gladiatorWizardry = [0.88f, 1.40f, 1.00f, 0.95f, 1.22f, 1.18f, 1.15f, 1.13f, 1.15f];
        int[] stages = [100, 200, 300, 400, 900, 1400, 2400, 3400, 5900];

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
