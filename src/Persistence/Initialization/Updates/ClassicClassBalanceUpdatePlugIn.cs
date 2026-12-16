// <copyright file="ClassicClassBalanceUpdatePlugIn.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Persistence.Initialization.Updates;

using System.Runtime.InteropServices;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Balances the classes of an existing classic (Season 1 content) database, see <see cref="ClassicClassBalance"/>.
/// </summary>
/// <remarks>
/// The classic data shares the Season 6 updates, so this update does nothing on a regular Season 6 database.
/// </remarks>
[PlugIn]
[Display(Name = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicClassBalanceUpdatePlugIn_Name), Description = nameof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicClassBalanceUpdatePlugIn_Description), ResourceType = typeof(MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources))]
[Guid("03B65B8B-8215-41CD-A852-896D42D8A9C4")]
public class ClassicClassBalanceUpdatePlugIn : UpdatePlugInBase
{
    /// <inheritdoc />
    public override string Name => MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicClassBalanceUpdatePlugIn_Name;

    /// <inheritdoc />
    public override string Description => MUnique.OpenMU.Persistence.Initialization.Properties.PlugInResources.ClassicClassBalanceUpdatePlugIn_Description;

    /// <inheritdoc />
    public override string DataInitializationKey => VersionSeasonSix.DataInitialization.Id;

    /// <inheritdoc />
    public override bool IsMandatory => true;

    /// <inheritdoc />
    public override DateTime CreatedAt => new(2026, 12, 15, 20, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    public override DateTime UpdatedAt => new(2026, 12, 16, 20, 0, 0, DateTimeKind.Utc);

    /// <inheritdoc />
    /// <remarks>
    /// Version 2 counts the attack speed: Soul Barrier 45 %, Magic Gladiator wizardry x0.75, faster spells
    /// of the wizards and the Magic Gladiator, Knight
    /// skill multiplier 200 % + 0.18 % per energy up to 380 %, Swell Life at most +100 % health.
    /// Version 3 counts the combo of the Knight: Soul Barrier 50 %, Elf damage +20 % instead of +30 %.
    /// Version 4 strengthens the strength Magic Gladiator: physical base damage strength/4 to strength/2.67,
    /// 0.06 defense and +0.003 % skill damage multiplier per strength.
    /// The balance sets absolute values, so it's just applied again.
    /// </remarks>
    public override int Version => 4;

    /// <inheritdoc />
    protected override ValueTask ApplyAsync(IContext context, GameConfiguration gameConfiguration)
    {
        if (ClassicContentRestriction.IsClassic(gameConfiguration))
        {
            ClassicClassBalance.Apply(context, gameConfiguration);
        }

        return ValueTask.CompletedTask;
    }
}
