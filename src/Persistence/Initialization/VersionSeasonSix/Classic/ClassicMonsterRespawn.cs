// <copyright file="ClassicMonsterRespawn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;

using MUnique.OpenMU.DataModel.Configuration;

/// <summary>
/// Shortens the respawn delay of the strong monsters of Tarkan and Icarus on the classic server,
/// which respawn after 20 or 30 seconds in the original data. The farm spots of these maps
/// are cleared within seconds, so the players spent most of the time waiting for them.
/// </summary>
/// <remarks>
/// Drakan is also used in the Devil Square. The mini bosses Ice Queen and Gorgon and the bosses
/// (see <see cref="ClassicBosses"/>) keep their longer delays.
/// </remarks>
public static class ClassicMonsterRespawn
{
    /// <summary>
    /// The respawn delay of the monsters.
    /// </summary>
    public static readonly TimeSpan RespawnDelay = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Gets the numbers of the monsters: Tantallos (58) and Beam Knight (61) of Tarkan, which respawn after 20 seconds
    /// in the original data, and Phantom Knight (72), Drakan (73, 20 seconds) and Great Drakan (75) of Icarus.
    /// </summary>
    public static IReadOnlyList<short> MonsterNumbers { get; } = [58, 61, 72, 73, 75];

    /// <summary>
    /// Sets the respawn delay of the monsters. It can be applied multiple times with the same result.
    /// </summary>
    /// <param name="gameConfiguration">The game configuration.</param>
    public static void Apply(GameConfiguration gameConfiguration)
    {
        foreach (var monster in gameConfiguration.Monsters.Where(m => MonsterNumbers.Contains(m.Number)))
        {
            monster.RespawnDelay = RespawnDelay;
        }
    }
}
