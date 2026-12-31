// <copyright file="ClassicExperienceUntil25ResetsUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Extends the additional experience of the <see cref="ClassicFirstResetsExperienceUpdatePlugIn"/> to the characters below
/// <see cref="Resets"/> resets in an existing classic (Season 1 content) database, see <see cref="ClassicPlugInDefaults.SetExperienceOfFirstResets"/>.
/// </summary>
/// <remarks>
/// The multipliers from <see cref="Resets"/> resets on, which may have been changed by hand, are kept.
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicExperienceUntil25ResetsUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicExperienceUntil25ResetsUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("4A97D3C5-E806-4B1F-9C62-08D1F7B35EA4")]
public class ClassicExperienceUntil25ResetsUpdatePlugIn : UpdatePlugInBase
{
    /// <summary>
    /// The number of resets from which on the experience stays as it is.
    /// </summary>
    internal const int Resets = 25;

    /// <inheritdoc />
    public override string Name => MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicExperienceUntil25ResetsUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicExperienceUntil25ResetsUpdatePlugIn_Description;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 31, 19, 10, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            ClassicPlugInDefaults.SetExperienceOfFirstResets(gameConfiguration, Resets, new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
        }

        return ValueTask.CompletedTask;
    }
}
