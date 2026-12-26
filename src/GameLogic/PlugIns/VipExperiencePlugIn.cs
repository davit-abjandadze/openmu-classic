// <copyright file="VipExperiencePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.Runtime.InteropServices;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Multiplies the experience of the characters of a VIP account (see <see cref="Stats.IsVip"/>), on every game server.
/// </summary>
/// <remarks>
/// <para>
/// The multiplier is applied on top of the experience rate of the game server. So a server which only VIP accounts can join
/// shouldn't have a higher rate for the same reason, otherwise they get both.
/// </para>
/// <para>
/// The bonus belongs to the account: the other members of a party neither gain nor lose by it, also not when the
/// money of a kill is split (see <see cref="MoneyDistribution"/>).
/// It ends as soon as the VIP status expires, even when the character is in the game.
/// </para>
/// </remarks>
[PlugIn]
[Display(Name = nameof(PlugInResources.VipExperiencePlugIn_Name), Description = nameof(PlugInResources.VipExperiencePlugIn_Description), ResourceType = typeof(PlugInResources))]
[Guid("250551CE-3457-423D-BD68-E0410EC2DBAD")]
public class VipExperiencePlugIn : IExperienceCalculationPlugIn, ISupportCustomConfiguration<VipExperienceConfiguration>, ISupportDefaultCustomConfiguration, IDisabledByDefault
{
    /// <inheritdoc />
    public VipExperienceConfiguration? Configuration { get; set; }

    /// <summary>
    /// Gets the experience multiplier which the player has because of its VIP status.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The multiplier; <c>1</c>, if the player isn't a VIP or the plugin is not active.</returns>
    public static float GetMultiplierOf(Player player)
    {
        if (!IsVip(player)
            || player.GameContext.PlugInManager.GetActivePlugInsOf<IExperienceCalculationPlugIn>().OfType<VipExperiencePlugIn>().FirstOrDefault() is not { } plugIn)
        {
            return 1;
        }

        return (plugIn.Configuration ?? new VipExperienceConfiguration()).Multiplier;
    }

    /// <inheritdoc />
    public ValueTask CalculateExperienceAsync(Player player, ExperienceCalculationArgs args)
    {
        if (IsVip(player))
        {
            args.Experience *= (this.Configuration ??= new VipExperienceConfiguration()).Multiplier;
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public object CreateDefaultConfig() => new VipExperienceConfiguration();

    private static bool IsVip(Player player) => player.Attributes?[Stats.IsVip] > 0;
}
