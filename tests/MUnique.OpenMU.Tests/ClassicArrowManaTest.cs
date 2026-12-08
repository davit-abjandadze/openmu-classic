// <copyright file="ClassicArrowManaTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence.Initialization.VersionSeasonSix.Classic;
using MUnique.OpenMU.Persistence.InMemory;

/// <summary>
/// Tests Triple Shot with the enhanced arrows worn by the elf which reported empty volleys.
/// </summary>
[TestFixture]
public class ClassicArrowManaTest
{
    /// <summary>
    /// Checks the casting threshold before and during Infinity Arrow.
    /// </summary>
    [Test]
    public async Task TripleShotConsumesTheDisplayedManaAsync()
    {
        var provider = new InMemoryPersistenceContextProvider();
        await new ClassicDataInitialization(provider, NullLoggerFactory.Instance).CreateInitialDataAsync(1, false).ConfigureAwait(false);
        using var context = provider.CreateNewContext();
        var configuration = (await context.GetAsync<GameConfiguration>().ConfigureAwait(false)).Single();
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var arrows = context.CreateNew<DataModel.Entities.Item>();
        arrows.Definition = configuration.Items.Single(i => i.Group == 4 && i.Number == 15);
        arrows.Level = 2;
        arrows.Durability = 100;
        await player.Inventory!.AddItemAsync(0, arrows).ConfigureAwait(false);
        var shot = new Persistence.BasicModel.SkillEntry { Skill = configuration.Skills.Single(s => s.Number == 24) };
        var buff = new Persistence.BasicModel.SkillEntry { Skill = configuration.Skills.Single(s => s.Number == 77) };

        async Task CheckCostAsync(int cost)
        {
            player.Attributes![Stats.CurrentMana] = cost - 1;
            Assert.That(await player.TryConsumeForSkillAsync(shot).ConfigureAwait(false), Is.False);
            Assert.That(player.Attributes[Stats.CurrentMana], Is.EqualTo(cost - 1));
            player.Attributes[Stats.CurrentMana] = cost;
            Assert.That(await player.TryConsumeForSkillAsync(shot).ConfigureAwait(false), Is.True);
            Assert.That(player.Attributes[Stats.CurrentMana], Is.Zero);
        }

        await CheckCostAsync(5).ConfigureAwait(false);
        await player.ApplyMagicEffectAsync(player, buff).ConfigureAwait(false);
        await CheckCostAsync(15).ConfigureAwait(false);
    }
}
