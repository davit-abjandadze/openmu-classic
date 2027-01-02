// <copyright file="BotSelfDefensePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.Bots;

using System.ComponentModel;
using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Offline;
using MUnique.OpenMU.GameLogic.PlayerActions;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Records attacks against offline characters with self-defense enabled so that
/// <see cref="CombatHandler"/> can prioritize the aggressor, and lets a hit shock interrupt a bot.
/// </summary>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.BotSelfDefensePlugIn_Name), Description = nameof(MUnique.OpenMU.GameLogic.Properties.PlugInResources.BotSelfDefensePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.GameLogic.Properties.PlugInResources))]
[Guid("7E2B9C41-5A8D-4F36-B190-3D6E84C7F215")]
public class BotSelfDefensePlugIn : IAttackableGotHitPlugIn, IPlayerAttackRestrictionPlugIn
{
    /// <inheritdoc />
    public void AttackableGotHit(IAttackable attackable, IAttacker attacker, HitInfo hitInfo)
    {
        if (hitInfo is { TriggersHitShock: true, HealthDamage: > 0 } && attackable is BotPlayer bot)
        {
            // The server only tells the game client about the shock, which then holds the player. A bot has no client.
            bot.Shock();
        }

        if (attackable is OfflinePlayer { MuHelperSettings.UseSelfDefense: true } defender
            && defender.CurrentMiniGame is null // event fights (Chaos Castle) leave no grudge outside
            && attacker is Player aggressor
            && aggressor is not OfflinePlayer
            && hitInfo.TotalDamage > 0
            && !hitInfo.Attributes.HasFlag(DamageAttributes.Reflected)
            && !ReferenceEquals(aggressor, attackable))
        {
            defender.RegisterAggressor(aggressor);
        }
    }

    /// <inheritdoc />
    public void CheckAttack(Player attacker, Player defender, CancelEventArgs eventArgs)
    {
        if (attacker is OfflinePlayer offline)
        {
            if (offline.Account?.IsBot != true
                && (offline.MuHelperSettings?.UseSelfDefense != true
                    || !ReferenceEquals(offline.RecentAggressor, defender)
                    || !BotPvpRules.IsLegalPvpTarget(offline, defender)))
            {
                eventArgs.Cancel = true;
            }
        }
        else if (attacker.Attributes?[Stats.IsMuHelperActive] > 0 && !NamedAttackTarget.Is(attacker, defender))
        {
            // The running MU Helper never damages players, only the attacks which its user aims at a player himself do.
            eventArgs.Cancel = true;
        }
    }
}
