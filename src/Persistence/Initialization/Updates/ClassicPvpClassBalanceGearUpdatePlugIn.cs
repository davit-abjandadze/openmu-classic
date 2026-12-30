// <copyright file="ClassicPvpClassBalanceGearUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Updates the classic PvP class, matchup and equipment factors, the vitality limit of the healing potions in PvP,
/// the separate Multi-Shot and Ice Arrow multipliers, the reduced damage of repeated Multi-Shot arrows on the same player
/// and of the second hit of the Wizard's Evil Spirit (version 10), the weapon factor in PvP (version 11),
/// the shorter, less likely slow of Ice and Ice Storm and the reduced damage of Flame Strike on players
/// with recalibrated matchup factors (version 12), the class adjustments of the matchup factors
/// from duels with the timing of the game client (version 13), the adjusted matchups of every
/// pairing with the reduced combo bonus, the reduced damage of a vanished attacker and the vitality damage of the Knight (version 14),
/// the matchups from duels between players with the habits of the recorded fights (version 15),
/// the matchups after a new search for tactics, mainly of the Wizard who teleports as often as he can (version 16),
/// and the matchups with the speed of the items on top of the limited speed by agility (version 17).
/// </summary>
/// <remarks>
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicPvpClassBalanceGearUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicPvpClassBalanceGearUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("7D2F4B91-C6E3-4A58-9B0D-E15A3C8F2A64")]
public class ClassicPvpClassBalanceGearUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string Name => Properties.PlugInResources.ClassicPvpClassBalanceGearUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => Properties.PlugInResources.ClassicPvpClassBalanceGearUpdatePlugIn_Description;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 17, 22, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    public override int Version => 17;

    /// <inheritdoc />
    public override DateTime UpdatedAt => new(2026, 12, 29, 11, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    public override IEnumerable<UpdateDependency> DependsOn => [typeof(ClassicMultiShotUpdatePlugIn).GUID, typeof(AddDragonSlasherPveMultiplierPlugIn).GUID];

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            ClassicElfSkills.ApplyPvpBalance(context, gameConfiguration);
            ClassicMagicGladiatorSkills.ApplyPvpBalance(context, gameConfiguration);
            ClassicIceSlow.Apply(context, gameConfiguration);
            ClassicPlugInDefaults.ActivatePvpClassBalance(gameConfiguration, context, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        }

        return ValueTask.CompletedTask;
    }
}
