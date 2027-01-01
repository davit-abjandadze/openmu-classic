// <copyright file="ClassicExperienceUntil15ResetsUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Ends the additional experience at 15 resets again in an existing classic (Season 1 content) database: takes back what the
/// <see cref="ClassicExperienceUntil25ResetsUpdatePlugIn"/> added, see <see cref="ClassicPlugInDefaults.ChangeExperienceMultipliers"/>.
/// </summary>
/// <remarks>
/// Multipliers which were changed by hand are kept.
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicExperienceUntil15ResetsUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicExperienceUntil15ResetsUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("B3E2C7D1-5F48-4A06-9D7B-C41A86E90F52")]
public class ClassicExperienceUntil15ResetsUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string Name => MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicExperienceUntil15ResetsUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicExperienceUntil15ResetsUpdatePlugIn_Description;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2027, 1, 1, 16, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            ClassicPlugInDefaults.ChangeExperienceMultipliers(gameConfiguration, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler(), (15, 0.75f, 0.5f), (20, 0.6f, 0.4f));
        }

        return ValueTask.CompletedTask;
    }
}
