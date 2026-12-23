// <copyright file="ClassicHitShockImmunityUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Protects players on the classic server from chained hit shocks and pushes of other players, see <see cref="ClassicHitShock"/>.
/// </summary>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicHitShockImmunityUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicHitShockImmunityUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("A3E6C1D4-7B2F-4E9A-8D5C-1F4B7E2A9C63")]
public class ClassicHitShockImmunityUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string Name => Properties.PlugInResources.ClassicHitShockImmunityUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => Properties.PlugInResources.ClassicHitShockImmunityUpdatePlugIn_Description;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 21, 20, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    /// <remarks>Version 1 protected only from hit shocks, for 1.5 seconds; version 2 from both for 2.5 seconds; version 3 for 1.8 seconds; version 4 for 1.5 seconds.
    /// Since version 5, the hit shock protection lasts 5 seconds and the push protection still 1.5 seconds.</remarks>
    public override int Version => 5;

    /// <inheritdoc />
    public override DateTime UpdatedAt => new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        // AddStatIfNotExists compares the instances, so it doesn't find an attribute which was loaded or added before.
        foreach (var attribute in new[] { Stats.PlayerHitShockImmunitySeconds, Stats.PlayerKnockbackImmunitySeconds })
        {
            if (gameConfiguration.Attributes.All(a => a.Id != attribute.Id))
            {
                this.AddStatIfNotExists(context, gameConfiguration, attribute);
            }
        }

        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            ClassicHitShock.Apply(context, gameConfiguration);
        }

        return ValueTask.CompletedTask;
    }
}
