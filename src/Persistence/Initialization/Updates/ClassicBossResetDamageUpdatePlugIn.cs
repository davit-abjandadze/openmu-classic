// <copyright file="ClassicBossResetDamageUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Activates the damage limit against the bosses in an existing classic (Season 1 content) database,
/// see <see cref="ClassicPlugInDefaults.ActivateBossResetDamage"/> and <see cref="ClassicBosses.MaxDamage"/>.
/// </summary>
/// <remarks>
/// Version 2 raised the factors by resets to three times the ones of version 1 (x0.1 instead of x0.033 at 55 resets).
/// Version 3 removes the factors and limits one hit to 9,000 instead.
/// Version 4 lets every hit keep at least 25% of its damage before the defense of the boss,
/// reduces the further arrows of one Triple Shot or Multi-Shot on the same boss to 40%, limits the poison to 1,000 damage at once,
/// and raises the damage of the Dark Knight classes to the bosses by 50%. It keeps the limit of one hit which the server owner set since version 3.
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicBossResetDamageUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicBossResetDamageUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("5E2B7C94-1D3A-4F68-9B0E-8A4C6D1F2E73")]
public class ClassicBossResetDamageUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string Name => Properties.PlugInResources.ClassicBossResetDamageUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => Properties.PlugInResources.ClassicBossResetDamageUpdatePlugIn_Description;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 21, 18, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    public override int Version => 4;

    /// <inheritdoc />
    public override DateTime UpdatedAt => new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
        => this.ApplyAsync(context, gameConfiguration, null);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration, int? installedVersion)
    {
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            ClassicPlugInDefaults.ActivateBossResetDamage(gameConfiguration, context, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler(), keepMaxDamage: installedVersion >= 3);
        }

        return ValueTask.CompletedTask;
    }
}
