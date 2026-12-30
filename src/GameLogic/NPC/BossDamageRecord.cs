// <copyright file="BossDamageRecord.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.NPC;

using System.Collections.Concurrent;

/// <summary>
/// Remembers how much damage each character dealt to a boss, so that its drop belongs to the ones who fought it,
/// instead of a player who only made the last hit.
/// </summary>
/// <remarks>
/// The damage is kept by the name of the character and not by the player object, so that it still counts after a reconnect during the fight.
/// </remarks>
internal sealed class BossDamageRecord
{
    private readonly ConcurrentDictionary<string, long> _damageByCharacter = new();

    /// <summary>
    /// Adds the damage of a hit.
    /// </summary>
    /// <param name="player">The player who dealt the damage.</param>
    /// <param name="damage">The damage, at most the remaining health of the boss.</param>
    public void Add(Player player, uint damage)
    {
        if (damage > 0 && player.SelectedCharacter?.Name is { Length: > 0 } name)
        {
            this._damageByCharacter.AddOrUpdate(name, damage, (_, sum) => sum + damage);
        }
    }

    /// <summary>
    /// Forgets the damage, e.g. because the boss respawned.
    /// </summary>
    public void Clear() => this._damageByCharacter.Clear();

    /// <summary>
    /// Gets the player whom, together with the own party, the drop belongs to: the damage of the members of a party counts together,
    /// and the highest damage wins. Who left the game doesn't count, and at least one of the party has to be on the map of the boss.
    /// </summary>
    /// <param name="killer">The player who made the last hit. The drop belongs to this one if nobody else dealt more damage.</param>
    /// <param name="map">The map of the boss.</param>
    /// <returns>The owner of the drop.</returns>
    public Player GetOwner(Player killer, GameMap map)
    {
        var owner = killer;
        var highestDamage = 0L;
        var killersGroup = GetGroup(killer);
        var groups = this._damageByCharacter
            .Select(entry => (Player: killer.GameContext.GetPlayerByCharacterName(entry.Key), Damage: entry.Value))
            .Where(entry => entry.Player is not null)
            .GroupBy(entry => GetGroup(entry.Player!), entry => (Player: entry.Player!, entry.Damage));
        foreach (var group in groups)
        {
            var present = group.OrderByDescending(entry => entry.Damage).Select(entry => entry.Player).FirstOrDefault(player => player.CurrentMap == map)
                ?? (group.Key as Party)?.PartyList.OfType<Player>().FirstOrDefault(player => player.CurrentMap == map);
            var damage = group.Sum(entry => entry.Damage);
            var isKillersGroup = ReferenceEquals(group.Key, killersGroup);
            if (present is null || damage < highestDamage || (damage == highestDamage && !isKillersGroup))
            {
                continue;
            }

            highestDamage = damage;
            owner = isKillersGroup ? killer : present;
        }

        return owner;
    }

    /// <inheritdoc />
    public override string ToString()
        => string.Join(", ", this._damageByCharacter.OrderByDescending(entry => entry.Value).Select(entry => $"{entry.Key} {entry.Value}"));

    private static object GetGroup(Player player) => (object?)player.Party ?? player;
}
