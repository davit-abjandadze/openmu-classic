// <copyright file="ClassicIceArrowFreezeChanceTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.Initialization.Skills;
using MUnique.OpenMU.Persistence.Initialization.Updates;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests the PvP freeze chance of Ice Arrow on the classic server (<see cref="ClassicIceArrow"/>)
/// and its <see cref="ClassicIceArrowFreezeChanceUpdatePlugIn"/>.
/// </summary>
[TestFixture]
public class ClassicIceArrowFreezeChanceTest
{
    /// <summary>
    /// A fresh classic database freezes players with 50 % and monsters as before,
    /// and Ice Arrow Strengthener shares the effect.
    /// </summary>
    [Test]
    public async Task FreshClassicDataHasPvpChanceAsync()
    {
        var (_, configuration) = await CreateConfigurationAsync(true).ConfigureAwait(false);
        var effect = GetFreezeEffect(configuration);

        Assert.That(effect.ChancePvp?.ConstantValue.Value, Is.EqualTo(0.5f));
        Assert.That(effect.ChancePvp?.RelatedValues, Is.Empty);
        Assert.That(effect.Chance, Is.Null);
        Assert.That(configuration.Skills.SingleOrDefault(s => s.Number == (short)SkillNumber.IceArrowStrengthener)?.MagicEffectDef, Is.SameAs(effect).Or.Null);
    }

    /// <summary>
    /// The update sets the PvP chance on an existing classic database, and applying it twice creates no duplicate.
    /// </summary>
    [Test]
    public async Task UpdateSetsPvpChanceOnClassicDataAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync(true).ConfigureAwait(false);
        var effect = GetFreezeEffect(configuration);
        effect.ChancePvp = null;
        var update = new ClassicIceArrowFreezeChanceUpdatePlugIn();

        await update.ApplyUpdateAsync(context, configuration).ConfigureAwait(false);
        var chancePvp = effect.ChancePvp;
        await update.ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        Assert.That(chancePvp?.ConstantValue.Value, Is.EqualTo(0.5f));
        Assert.That(effect.ChancePvp, Is.SameAs(chancePvp));
        Assert.That(effect.Chance, Is.Null);
        Assert.That(configuration.MagicEffects.Count(e => e.Number == effect.Number), Is.EqualTo(1));
    }

    /// <summary>
    /// The update doesn't change a regular Season 6 database.
    /// </summary>
    [Test]
    public async Task UpdateDoesNotChangeRegularSeasonSixAsync()
    {
        var (context, configuration) = await CreateConfigurationAsync(false).ConfigureAwait(false);
        var effect = GetFreezeEffect(configuration);
        Assert.That(effect.ChancePvp, Is.Null);

        await new ClassicIceArrowFreezeChanceUpdatePlugIn().ApplyUpdateAsync(context, configuration).ConfigureAwait(false);

        Assert.That(effect.ChancePvp, Is.Null);
        Assert.That(effect.Chance, Is.Null);
    }

    private static MagicEffectDefinition GetFreezeEffect(GameConfiguration configuration)
    {
        var effect = configuration.Skills.Single(s => s.Number == (short)SkillNumber.IceArrow).MagicEffectDef;
        Assert.That(effect?.Number, Is.EqualTo((short)MagicEffectNumber.Freeze));
        return effect!;
    }

    private static async Task<(IContext Context, GameConfiguration Configuration)> CreateConfigurationAsync(bool classic)
    {
        var provider = new InMemoryPersistenceContextProvider();
        Persistence.Initialization.DataInitializationBase initialization = classic
            ? new ClassicDataInitialization(provider, NullLoggerFactory.Instance)
            : new Persistence.Initialization.VersionSeasonSix.DataInitialization(provider, NullLoggerFactory.Instance);
        await initialization.CreateInitialDataAsync(1, false).ConfigureAwait(false);
        var context = provider.CreateNewContext();
        var configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).Single();
        return (context, configuration);
    }
}
