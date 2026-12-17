// <copyright file="WizardTeleportAction.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions;

using System.ComponentModel;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameLogic.Views.World;
using MUnique.OpenMU.Pathfinding;

/// <summary>
/// Action to warp to another place through a gate.
/// </summary>
public class WizardTeleportAction
{
    private const ushort TeleportSkillId = 6;
    private const ushort TeleportTargetSkillId = 15;

    private static readonly TimeSpan TeleportCooldown = TimeSpan.FromSeconds(4);

    /// <summary>
    /// The time by which a teleport may come earlier than the <see cref="TeleportCooldown"/> allows.
    /// The client waits the same cooldown, but counts it from sending the request, while we count it
    /// from receiving it: when the previous request was delayed more on its way, the next one arrives
    /// a bit too early and would be refused, although the player waited the whole cooldown.
    /// </summary>
    private static readonly TimeSpan TeleportCooldownTolerance = TimeSpan.FromMilliseconds(500);

    private static readonly short[] PreventingMagicEffects =
    {
        0x39, // Stone
        0x3D, // Stun
        0x48, // Sleep
        0x92, // Freeze2
        0x93, // Earth Binds
    };

    /// <summary>
    /// Tries to teleport to the specified target with the teleport skill.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="target">The target.</param>
    public async ValueTask TryTeleportWithSkillAsync(Player player, Point target)
    {
        if (!player.IsAtSafezone()
            && player.IsActive()
            && player.TeleportCooldownUntil <= DateTime.UtcNow + TeleportCooldownTolerance
            && player.SkillList?.GetSkill(TeleportSkillId) is { } skillEntry
            && skillEntry.Skill is { } skill
            && player.CurrentMap!.Terrain.WalkMap[target.X, target.Y]
            && !player.CurrentMap.Terrain.SafezoneMap[target.X, target.Y]
            && IsInTeleportRange(player, target, skill)
            && CanPlayerBeTeleported(player)
            && !IsTeleportPreventedByPlugIns(player, target)
            && await player.TryConsumeForSkillAsync(skillEntry).ConfigureAwait(false))
        {
            player.TeleportCooldownUntil = DateTime.UtcNow + TeleportCooldown;
            _ = Task.Run(() => player.TeleportAsync(target, skill));
        }
        else
        {
            await player.InvokeViewPlugInAsync<ITeleportPlugIn>(p => p.ShowTeleportedAsync()).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Tries to teleport the target with the 'Teleport Ally' skill.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="targetId">The target identifier.</param>
    /// <param name="target">The target.</param>
    public async ValueTask TryTeleportTargetWithSkillAsync(Player player, ushort targetId, Point target)
    {
        if (!player.IsAtSafezone()
            && player.IsActive()
            && player.SkillList?.GetSkill(TeleportTargetSkillId) is { } skillEntry
            && skillEntry.Skill is { } skill
            && player.Party is not null
            && player.CurrentMap!.Terrain.WalkMap[target.X, target.Y]
            && !player.CurrentMap.Terrain.SafezoneMap[target.X, target.Y]
            && await player.GetObservingPlayerWithIdAsync(targetId).ConfigureAwait(false) is { } targetPlayer
            && targetPlayer.Party == player.Party
            && targetPlayer.IsActive()
            && CanPlayerBeTeleported(targetPlayer)
            && targetPlayer.IsInRange(target, skill.Range + 1)
            && !IsTeleportPreventedByPlugIns(targetPlayer, target)
            && await player.TryConsumeForSkillAsync(skillEntry).ConfigureAwait(false))
        {
            _ = Task.Run(() => targetPlayer.TeleportAsync(target, skill));
        }
    }

    /// <summary>
    /// Determines whether the target is in the range of the teleport skill. A player who teleports while
    /// walking is a step or two ahead of us, because we are still pacing the steps of his walk, so the
    /// range tolerates that lag. The client checks the range from its own position.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="target">The target.</param>
    /// <param name="skill">The teleport skill.</param>
    /// <returns><c>true</c> if the target is in range.</returns>
    private static bool IsInTeleportRange(Player player, Point target, Skill skill)
    {
        return player.IsInRange(target, skill.Range + (int)Math.Ceiling(player.GetWalkLagTolerance()));
    }

    private static bool CanPlayerBeTeleported(Player player)
    {
        return !player.MagicEffectList.ContainsAnyEffect(PreventingMagicEffects);
    }

    private static bool IsTeleportPreventedByPlugIns(Player player, Point target)
    {
        if (player.GameContext.PlugInManager.GetPlugInPoint<IPlayerTeleportRestrictionPlugIn>() is not { } plugInPoint)
        {
            return false;
        }

        var eventArgs = new CancelEventArgs();
        plugInPoint.CheckTeleport(player, target, eventArgs);
        return eventArgs.Cancel;
    }
}
