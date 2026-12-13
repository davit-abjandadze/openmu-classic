// <copyright file="ClassicOlympiadUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;
using Resources = MUnique.OpenMU.GameLogic.Properties.PlugInResources;

/// <summary>
/// Enables the weekly Olympiad on existing Classic servers with a duel arena.
/// </summary>
[PlugIn]
[Guid("55E6B0AB-8E15-462C-AF28-7FB4266CC7F3")]
[Display(Name = nameof(Resources.Olympiad_Name), Description = nameof(Resources.Olympiad_Description), ResourceType = typeof(Resources))]
public sealed class ClassicOlympiadUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string Name => Resources.Olympiad_Name;

    /// <inheritdoc />
    public override string Description => Resources.Olympiad_Description;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => bool.TryParse(Environment.GetEnvironmentVariable("OLDMU_ENABLE_OLYMPIAD"), out var enabled) && enabled;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 13, 0, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    public override IEnumerable<UpdateDependency> DependsOn => [new UpdateDependency(typeof(ClassicDuelUpdatePlugIn).GUID)];

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            var key = typeof(OlympiadPlugIn).GUID;
            var config = gameConfiguration.PlugInConfigurations.SingleOrDefault(c => c.TypeId == key);
            if (config is null)
            {
                config = context.CreateNew<PlugInConfiguration>();
                config.SetGuid(key);
                config.TypeId = key;
                gameConfiguration.PlugInConfigurations.Add(config);
            }

            config.IsActive = true;
            if (string.IsNullOrEmpty(config.CustomConfiguration))
            {
                config.SetConfiguration(new OlympiadConfiguration(), new ConfigureNpcTalkPlugInsPlugInBase.IdReferenceHandler());
            }

            var coins = OlympiadPlugIn.Coins;
            var persistent = gameConfiguration.Attributes.FirstOrDefault(a => a.Id == coins.Id);
            if (persistent is null)
            {
                persistent = context.CreateNew<AttributeDefinition>(coins.Id, coins.Designation, coins.Description);
                gameConfiguration.Attributes.Add(persistent);
            }

            foreach (var characterClass in gameConfiguration.CharacterClasses.Where(c => c.StatAttributes.All(a => a.Attribute?.Id != coins.Id)))
            {
                characterClass.StatAttributes.Add(context.CreateNew<StatAttributeDefinition>(persistent, 0, false));
            }
        }

        return ValueTask.CompletedTask;
    }
}
