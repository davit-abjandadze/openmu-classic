// <copyright file="FollowPartyMemberAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions.Party;

using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Warps a player to the map of a member of its party. It's nothing else than a warp of the warp list, with the same costs and
/// requirements - this action only picks the entry from which the member is reached on foot, on the shortest way.
/// The game client walks the rest.
/// </summary>
public class FollowPartyMemberAction
{
    private readonly WarpAction _warpAction = new();

    /// <summary>
    /// Warps the player to the map of the party member with the given name.
    /// </summary>
    /// <param name="player">The player who follows.</param>
    /// <param name="characterName">The character name of the party member.</param>
    public async ValueTask FollowAsync(Player player, string? characterName)
    {
        if (player.Party is not { } party)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.YouAreNotInParty)).ConfigureAwait(false);
            return;
        }

        var member = party.PartyList.FirstOrDefault(m => string.Equals(m.Name, characterName, StringComparison.OrdinalIgnoreCase));
        if (member is null || Equals(member, player))
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.PlayerIsNotInYourParty), characterName ?? string.Empty).ConfigureAwait(false);
            return;
        }

        if (SelectWarp(player, member) is not { } warpInfo)
        {
            await player.ShowLocalizedBlueMessageAsync(nameof(PlayerMessage.FollowNotPossible), member.Name).ConfigureAwait(false);
            return;
        }

        await this._warpAction.WarpToAsync(player, warpInfo).ConfigureAwait(false);
    }

    /// <summary>
    /// Selects the entry of the warp list which leads to the party member.
    /// </summary>
    /// <param name="player">The player who follows.</param>
    /// <param name="member">The party member.</param>
    /// <returns>
    /// The entry with the shortest way to the member. Entries for which the level of the player is too low are only selected when
    /// there is no other one. <see langword="null"/>, if there is no way to the member, e.g. because it's in an event.
    /// </returns>
    internal static WarpInfo? SelectWarp(Player player, IPartyMember member)
    {
        if (!member.IsConnected || member is Player { CurrentMiniGame: not null } || member.CurrentMap is not { } map)
        {
            return null;
        }

        return SelectWarp(player, map, member.Position);
    }

    /// <summary>
    /// Selects the entry of the warp list from which a place is reached on foot.
    /// </summary>
    /// <param name="player">The player who wants to go there.</param>
    /// <param name="map">The map.</param>
    /// <param name="target">The place on the map.</param>
    /// <returns>The entry with the shortest way, like for a party member; <see langword="null"/>, if there is no way to the place.</returns>
    internal static WarpInfo? SelectWarp(Player player, GameMap map, Point target)
        => SelectWarp(player, map, new WalkDistances(map.Terrain.WalkMap, target));

    /// <summary>
    /// Selects the entry of the warp list from which a place is reached on foot.
    /// </summary>
    /// <param name="player">The player who wants to go there.</param>
    /// <param name="map">The map.</param>
    /// <param name="distances">The distances to the place on the map.</param>
    /// <returns>The entry with the shortest way, like for a party member; <see langword="null"/>, if there is no way to the place.</returns>
    internal static WarpInfo? SelectWarp(Player player, GameMap map, WalkDistances distances)
    {
        var warps = player.GameContext.Configuration.WarpList
            .Where(warp => warp.IsWarpable && warp.Gate?.Map?.Number == map.MapId)
            .ToList();
        if (warps.Count == 0)
        {
            return null;
        }

        var level = player.Attributes?[Stats.Level] ?? 0;
        return warps
            .Select(warp => (Warp: warp, Distance: distances.GetDistance(warp.Gate!)))
            .Where(entry => entry.Distance is not null)
            .OrderBy(entry => (player.SelectedCharacter?.GetEffectiveMoveLevelRequirement(entry.Warp.LevelRequirement) ?? 0) > level)
            .ThenBy(entry => entry.Distance)
            .Select(entry => entry.Warp)
            .FirstOrDefault();
    }
}
