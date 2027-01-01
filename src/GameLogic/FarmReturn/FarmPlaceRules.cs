// <copyright file="FarmPlaceRules.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.FarmReturn;

using System.ComponentModel;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MuHelper;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.GameLogic.PlayerActions.Party;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// The rules for the way to a hunting ground.
/// </summary>
/// <remarks>
/// It's the way which the player could take, too, like after a member of the party: on foot, if the place can be reached
/// that way. Otherwise, it's a warp of the warp list with the same level requirement and costs, and then the walk from there.
/// It isn't possible for murderers.
/// </remarks>
internal static class FarmPlaceRules
{
    /// <summary>
    /// Checks whether a character may go to a place now.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="place">The place.</param>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The result.</returns>
    internal static async ValueTask<FarmPlaceCheck> CheckAsync(Player player, FarmPlace place, FarmReturnConfiguration configuration)
    {
        if (player.SelectedCharacter is not { } character)
        {
            return Refuse(FarmReturnResult.Failed);
        }

        if (character is { State: >= HeroState.PlayerKiller1stStage, CharacterStatus: not CharacterStatus.GameMaster })
        {
            return Refuse(FarmReturnResult.Murderer);
        }

        var point = new Point(place.X, place.Y);
        if (await player.GameContext.GetMapAsync(place.MapNumber.ToUnsigned()).ConfigureAwait(false) is not { Definition.IsActive: true } map
            || !map.Terrain.WalkMap[point.X, point.Y]
            || map.Terrain.SafezoneMap[point.X, point.Y])
        {
            return Refuse(FarmReturnResult.PlaceNotAvailable);
        }

        if (IsNearBoss(map, point, configuration.MinimumBossDistance))
        {
            return Refuse(FarmReturnResult.NearBoss);
        }

        var way = new WalkDistances(map.Terrain.WalkMap, point);
        var helper = player.GameContext.FeaturePlugIns.GetPlugIn<MuHelperFeaturePlugIn>()?.Configuration ?? new MuHelperConfiguration();
        var startCosts = MuHelperZenCostCalculator.Calculate(player, helper, DateTime.UtcNow);
        if (player.CurrentMap == map && way.IsReachable(player.Position))
        {
            return player.Money < startCosts
                ? Refuse(FarmReturnResult.NotEnoughZen, startCosts)
                : new(new FarmReturnAnswer(FarmReturnResult.Accepted), way, StartCosts: startCosts);
        }

        if (FollowPartyMemberAction.SelectWarp(player, map, way) is not { Gate: { } warpGate } warp)
        {
            return Refuse(FarmReturnResult.PlaceNotAvailable);
        }

        var requiredLevel = character.GetEffectiveMoveLevelRequirement(warp.LevelRequirement);
        if (requiredLevel > player.Attributes?[Stats.Level])
        {
            return Refuse(FarmReturnResult.LevelTooLow, requiredLevel);
        }

        if (map.Definition.TryGetRequirementError(player, out _))
        {
            return Refuse(FarmReturnResult.MapRequirement);
        }

        if (player.Money < warp.Costs + startCosts)
        {
            return Refuse(FarmReturnResult.NotEnoughZen, warp.Costs + startCosts);
        }

        return new(new FarmReturnAnswer(FarmReturnResult.Accepted), way, warpGate, warp.Costs, startCosts);
    }

    /// <summary>
    /// Determines whether the content of the server is open for the warp, e.g. an event map may be closed.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="check">The accepted result of the check.</param>
    /// <returns><c>true</c>, if the player may enter it.</returns>
    internal static async ValueTask<bool> MayEnterAsync(Player player, FarmPlaceCheck check)
    {
        if (check.WarpGate is not { } warpGate
            || player.GameContext.PlugInManager.GetPlugInPoint<IWarpGateEnteringPlugIn>() is not { } plugInPoint)
        {
            return true;
        }

        var eventArgs = new CancelEventArgs();
        await plugInPoint.WarpGateEnteringAsync(player, warpGate, eventArgs).ConfigureAwait(false);
        return !eventArgs.Cancel;
    }

    /// <summary>
    /// Checks whether the player can save the place where the character is.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="configuration">The configuration.</param>
    /// <returns><see cref="FarmReturnResult.Accepted"/>, <see cref="FarmReturnResult.NearBoss"/> or <see cref="FarmReturnResult.PlaceNotAvailable"/>.</returns>
    internal static FarmReturnResult CheckCurrentPlace(Player player, FarmReturnConfiguration configuration)
    {
        if (player is not { IsAlive: true, IsTeleporting: false, CurrentMiniGame: null, DuelRoom: null, OlympiadReturn: null, CurrentMap: { } map }
            || player.IsAtSafezone()
            || !map.Terrain.WalkMap[player.Position.X, player.Position.Y]
            || FollowPartyMemberAction.SelectWarp(player, map, player.Position) is null)
        {
            return FarmReturnResult.PlaceNotAvailable;
        }

        return IsNearBoss(map, player.Position, configuration.MinimumBossDistance) ? FarmReturnResult.NearBoss : FarmReturnResult.Accepted;
    }

    /// <summary>
    /// Determines whether a boss appears close to the place. Otherwise, the characters would be back at the boss right after each death.
    /// </summary>
    private static bool IsNearBoss(GameMap map, Point point, int minimumDistance)
        => minimumDistance > 0
            && map.Definition.MonsterSpawns.Any(spawn =>
                spawn is { SpawnTrigger: SpawnTrigger.Automatic, MonsterDefinition: { } monster }
                && monster.RespawnDelay >= BossRespawnStore.MinimumRespawnDelay
                && point.EuclideanDistanceTo(new Point(Math.Clamp(point.X, spawn.X1, spawn.X2), Math.Clamp(point.Y, spawn.Y1, spawn.Y2))) < minimumDistance);

    private static FarmPlaceCheck Refuse(FarmReturnResult result, int value = 0) => new(new FarmReturnAnswer(result, value));
}
