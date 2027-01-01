// <copyright file="PveBuffPlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.GameLogic.NPC;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Lets the characters of an account with the <see cref="Status"/> deal more damage to monsters and bosses, and have more
/// defense against them and take less damage.
/// </summary>
/// <remarks>
/// The status is sold for donations, so it must not decide a contest between players: it never changes the damage between players
/// (also not through their summoned monsters), it rests in mini games like the Devil Square, whose players compete for the rewards,
/// and what it adds to a hit on a boss doesn't count for its drop (see <see cref="HitInfo.OwnDamage"/>).
/// Like the VIP status, it's an <see cref="AccountAttributeGrant"/>, so it ends by itself.
/// </remarks>
[Guid("B9F7C1D2-6A0E-4B52-9D83-2C47E1F5A6B8")]
[PlugIn]
[Display(Name = nameof(PlugInResources.PveBuffPlugIn_Name), Description = nameof(PlugInResources.PveBuffPlugIn_Description), ResourceType = typeof(PlugInResources))]
public sealed class PveBuffPlugIn : IFeaturePlugIn, IObjectAddedToMapPlugIn, ISupportCustomConfiguration<PveBuffConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <summary>
    /// The number of the effect which shows the icon and the remaining time in the client. The client has a fixed list of them,
    /// so it can't be configured; this one is otherwise the experience bonus of a party item, which doesn't exist on the server
    /// and has no logic in the client.
    /// </summary>
    public const byte EffectNumber = 112;

    /// <summary>Gets the attribute which is granted to an account with the buff.</summary>
    public static AttributeDefinition Status { get; } = new(new Guid("5E0C3B7A-91D4-4F26-8A6B-D7F2140C9E35"), "Has PvE Buff", "The flag, if an account deals more damage to monsters and takes less from them.");

    /// <inheritdoc />
    public PveBuffConfiguration? Configuration { get; set; }

    /// <summary>Gets or sets the clock; tests replace it.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>Gets the icon. It only shows the status: the factors apply to the hits, because they depend on the opponent.</summary>
    private static AccountStatusIcon Icon { get; } = new(EffectNumber, "PvE Buff", Status);

    private PveBuffConfiguration Factors => this.Configuration ??= new PveBuffConfiguration();

    /// <summary>
    /// Gets the damage which the attacker deals to the defender with one hit.
    /// </summary>
    /// <param name="attacker">The attacking player.</param>
    /// <param name="defender">The defender.</param>
    /// <param name="damage">The damage of the hit, after the defense of the defender.</param>
    /// <returns>The damage; unchanged, if the attacker has no active buff or the defender isn't a monster.</returns>
    public static int GetDealtDamage(Player attacker, IAttackable defender, int damage)
        => damage > 0 && defender is Monster { SummonedBy: null } && GetActive(attacker) is { } plugIn
            ? Math.Max(1, (int)(damage * plugIn.Factors.DealtDamageFactor))
            : damage;

    /// <summary>
    /// Gets the defense of the defender against one hit of the attacker.
    /// </summary>
    /// <param name="defender">The defender.</param>
    /// <param name="attacker">The attacker.</param>
    /// <param name="defense">The defense without the buff.</param>
    /// <returns>The defense; unchanged, if the defender isn't a player with an active buff or the attacker isn't a monster.</returns>
    public static int GetDefense(IAttackable defender, IAttacker attacker, int defense)
        => defense > 0 && attacker is Monster { SummonedBy: null } && defender is Player player && GetActive(player) is { } plugIn
            ? (int)(defense * plugIn.Factors.DefenseFactor)
            : defense;

    /// <summary>
    /// Gets the damage which the defender takes from one hit of the attacker.
    /// </summary>
    /// <param name="defender">The defending player.</param>
    /// <param name="attacker">The attacker.</param>
    /// <param name="damage">The damage of the hit, after the defense of the player.</param>
    /// <returns>The damage; unchanged, if the defender has no active buff or the attacker isn't a monster.</returns>
    public static int GetTakenDamage(Player defender, IAttacker attacker, int damage)
        => damage > 0 && attacker is Monster { SummonedBy: null } && GetActive(defender) is { } plugIn
            ? Math.Max(1, (int)(damage * plugIn.Factors.TakenDamageFactor))
            : damage;

    /// <inheritdoc />
    public object CreateDefaultConfig() => new PveBuffConfiguration();

    /// <inheritdoc />
    public ValueTask ObjectAddedToMapAsync(GameMap map, ILocateable addedObject)
        => addedObject is Player player && player.GameContext.Configuration.MagicEffects?.Any(e => e.Number == EffectNumber) is not true
            ? Icon.ShowAsync(player, this.Clock.GetUtcNow().UtcDateTime)
            : ValueTask.CompletedTask;

    /// <summary>Gets the plugin, if the buff of the player works right now.</summary>
    private static PveBuffPlugIn? GetActive(Player player)
        => player.CurrentMiniGame is null && player.Attributes?[Status] > 0
            ? player.GameContext.FeaturePlugIns.GetPlugIn<PveBuffPlugIn>()
            : null;
}
