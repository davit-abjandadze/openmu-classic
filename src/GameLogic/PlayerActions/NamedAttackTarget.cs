// <copyright file="NamedAttackTarget.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlayerActions;

using System.Threading;

/// <summary>
/// The player whom the client of the attacker named as the target of the attack which is executed right now.
/// </summary>
/// <remarks>
/// The MU Helper of the client aims only at monsters. The client names another player only when its user attacks
/// him, e.g. with Ctrl held, so this tells a manual attack from the hits of the helper while it's running.
/// It's a value of the execution context, so it also applies to the hits which land later, and ends when the
/// asynchronous method which calls <see cref="Enter"/> returns.
/// Nova doesn't use it: the client names whoever is under the cursor at its release, also without Ctrl.
/// </remarks>
internal static class NamedAttackTarget
{
    private static readonly AsyncLocal<Attack?> Current = new();

    /// <summary>
    /// Makes the hits of the current asynchronous method and the methods it calls count as an attack on the named target.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <param name="target">The target which was named by the client; nothing changes, if it isn't a player.</param>
    public static void Enter(Player attacker, IAttackable? target)
    {
        if (target is Player player)
        {
            Current.Value = new Attack(attacker, player);
        }
    }

    /// <summary>
    /// Determines whether the attack which is executed right now is one of the attacker on the defender as its named target.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <param name="defender">The attacked player.</param>
    /// <returns><c>true</c>, if the client of the attacker named the defender.</returns>
    public static bool Is(Player attacker, Player defender)
        => Current.Value is { } attack && attack.Attacker == attacker && attack.Target == defender;

    private sealed record Attack(Player Attacker, Player Target);
}
