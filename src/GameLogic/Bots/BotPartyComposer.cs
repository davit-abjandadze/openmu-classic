// <copyright file="BotPartyComposer.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Bots;

using MUnique.OpenMU.GameLogic.Offline;

/// <summary>
/// Groups bot candidates into hunting parties of mixed classes.
/// Each party holds every class once at most, and its elf is a buffer if one is available.
/// All members sit within the level gap above the lowest one, so party span never exceeds it.
/// </summary>
internal static class BotPartyComposer
{
    /// <summary>
    /// Composes parties from level-ordered candidates. The first member of a party is its leader.
    /// </summary>
    /// <param name="candidates">The bots without a party, ordered by effective level.</param>
    /// <param name="canHuntTogether">Tells whether the first bot can get to the place of the second one; <c>null</c> if all can.</param>
    internal static Formation Compose(IReadOnlyList<OfflinePlayer> candidates, Func<OfflinePlayer, OfflinePlayer, bool>? canHuntTogether = null)
    {
        var remaining = candidates.ToList();
        var parties = new List<IReadOnlyList<OfflinePlayer>>();
        var waitingBuffers = new List<OfflinePlayer>();

        while (remaining.Count > 0)
        {
            var lowest = remaining[0];
            remaining.RemoveAt(0);

            // Buffers always group up. Others may stay solo for variety.
            if (!BotBuild.IsSupportElf(lowest) && Rand.NextInt(0, 100) >= BotPartyPolicy.PartiedSharePercent)
            {
                continue;
            }

            var targetSize = Rand.NextInt(BotPartyPolicy.MinPartySize, BotPartyPolicy.MaxPartySize + 1);
            var members = PickCompanions(remaining, lowest, targetSize - 1, canHuntTogether);
            if (members.Count + 1 < BotPartyPolicy.MinPartySize)
            {
                if (BotBuild.IsSupportElf(lowest))
                {
                    waitingBuffers.Add(lowest);
                }

                continue;
            }

            remaining.RemoveAll(members.Contains);
            members.Insert(0, lowest);

            // The leader decides where the party hunts, by what it can kill itself - a buffer can't.
            var leader = members.Find(m => !BotBuild.IsSupportElf(m)) ?? lowest;
            members.Remove(leader);
            members.Insert(0, leader);
            parties.Add(members);
        }

        return new Formation(parties, waitingBuffers);
    }

    /// <summary>
    /// Picks the companion of each other class whose level is the closest, the buffer first.
    /// </summary>
    private static List<OfflinePlayer> PickCompanions(List<OfflinePlayer> remaining, OfflinePlayer lowest, int count, Func<OfflinePlayer, OfflinePlayer, bool>? canHuntTogether)
    {
        var level = BotResetHandler.GetEffectiveLevel(lowest);
        var highestLevel = level + BotPartyPolicy.GetMaxLevelGap(level);
        var ownLine = BotBuild.GetClassLine(lowest);
        return remaining
            .TakeWhile(c => BotResetHandler.GetEffectiveLevel(c) <= highestLevel)
            .Where(c => BotBuild.GetClassLine(c) != ownLine)
            .Where(c => canHuntTogether?.Invoke(c, lowest) is not false)
            .GroupBy(BotBuild.GetClassLine)
            .Select(line => line.FirstOrDefault(BotBuild.IsSupportElf) ?? line.First())
            .OrderByDescending(BotBuild.IsSupportElf)
            .Take(count)
            .ToList();
    }

    /// <summary>
    /// The outcome of one formation pass.
    /// </summary>
    /// <param name="Parties">The formed parties.</param>
    /// <param name="UnplacedBuffers">Buffers which found no party and hunt solo.</param>
    internal sealed record Formation(
        IReadOnlyList<IReadOnlyList<OfflinePlayer>> Parties,
        IReadOnlyList<OfflinePlayer> UnplacedBuffers);
}
