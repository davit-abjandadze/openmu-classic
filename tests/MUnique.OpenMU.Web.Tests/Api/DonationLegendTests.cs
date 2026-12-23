// <copyright file="DonationLegendTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.Threading;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.Legend;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Web.AdminPanel.API;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests for the Legend reward of the <see cref="DonationController"/> and for the mark of its accounts in the ranking.
/// </summary>
[TestFixture]
public class DonationLegendTests
{
    private InMemoryPersistenceContextProvider _persistence = null!;
    private GameConfiguration _configuration = null!;
    private DonationController _controller = null!;
    private Dictionary<string, byte> _online = null!;

    /// <summary>
    /// Sets up an offline account with two characters and another account.
    /// </summary>
    /// <returns>The task.</returns>
    [SetUp]
    public async Task SetupAsync()
    {
        this._persistence = new InMemoryPersistenceContextProvider();
        using (var context = this._persistence.CreateNewContext())
        {
            this._configuration = context.CreateNew<GameConfiguration>();
            foreach (var status in new[] { Stats.IsVip, LegendPlugIn.Status })
            {
                var attribute = context.CreateNew<AttributeDefinition>();
                attribute.Id = status.Id;
                attribute.Designation = status.Designation;
                this._configuration.Attributes.Add(attribute);
            }
        }

        using (var context = this._persistence.CreateNewPlayerContext(this._configuration))
        {
            foreach (var (loginName, characters) in new[] { ("donor", new[] { "Hunter", "Mage" }), ("other", ["Elf"]) })
            {
                var account = context.CreateNew<Account>();
                account.LoginName = loginName;
                foreach (var name in characters)
                {
                    var character = context.CreateNew<Character>();
                    character.Name = name;
                    account.Characters.Add(character);
                }
            }

            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        this._online = [];
        var login = new Mock<ILoginServer>();
        login.Setup(l => l.GetSnapshotAsync()).Returns(() => ValueTask.FromResult(this._online));
        var configurations = new Mock<IDataSource<GameConfiguration>>();
        configurations.Setup(c => c.GetOwnerAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(this._configuration);
        this._controller = new DonationController(new AccountWriteOperations(this._persistence, configurations.Object, login.Object, AdminOperationTestServices.CreateExecutor()));
    }

    /// <summary>The days of two packages add up in one grant, and VIP days are only given when the package has some.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task DaysAddUpAsync()
    {
        var before = DateTime.UtcNow;
        await this.GrantAsync("Hunter", 7, 0).ConfigureAwait(false);
        Assert.That((await this.GetGrantsAsync("donor").ConfigureAwait(false)).Select(g => g.Attribute), Is.EqualTo(new[] { LegendPlugIn.Status }));

        var result = await this.GrantAsync("Mage", 30, 14).ConfigureAwait(false);

        var grants = await this.GetGrantsAsync("donor").ConfigureAwait(false);
        Assert.That(grants, Has.Count.EqualTo(2));
        var legend = grants.Single(g => g.Attribute == LegendPlugIn.Status);
        Assert.That(legend.Value, Is.EqualTo(1));
        Assert.That(legend.ValidUntil, Is.InRange(before.AddDays(37), DateTime.UtcNow.AddDays(37)));
        Assert.That(grants.Single(g => g.Attribute == Stats.IsVip).ValidUntil, Is.InRange(before.AddDays(14), DateTime.UtcNow.AddDays(14)));
        Assert.That((string?)result["loginName"], Is.EqualTo("donor"));
        Assert.That((DateTime?)result["legendUntil"], Is.EqualTo(legend.ValidUntil));
        Assert.That(await this.GetGrantsAsync("other").ConfigureAwait(false), Is.Empty);
    }

    /// <summary>A refused reward gives nothing, also not a part of the package.</summary>
    /// <param name="characterName">The name of the character.</param>
    /// <param name="days">The Legend days.</param>
    /// <param name="vipDays">The VIP days.</param>
    /// <param name="isOnline">If set to <c>true</c>, the account is in the game.</param>
    /// <returns>The task.</returns>
    [TestCase("Nobody", 7, 0, false)]
    [TestCase("Hunter", 0, 30, false)]
    [TestCase("Hunter", 7, -1, false)]
    [TestCase("Hunter", 7, AccountWriteOperations.MaximumVipDays + 1, false)]
    [TestCase("Hunter", 7, 30, true)]
    public async Task RefusedRewardGivesNothingAsync(string characterName, int days, int vipDays, bool isOnline)
    {
        if (isOnline)
        {
            this._online.Add("donor", 0);
        }

        Assert.That(async () => await this.GrantAsync(characterName, days, vipDays).ConfigureAwait(false), Throws.InstanceOf<AdminOperationException>());

        Assert.That(await this.GetGrantsAsync("donor").ConfigureAwait(false), Is.Empty);
    }

    /// <summary>All characters of an account with the valid status are marked, others aren't.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task CharactersWithStatusAsync()
    {
        await this.GrantAsync("Hunter", 7, 0).ConfigureAwait(false);

        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        ValueTask<IReadOnlySet<string>> GetAsync(Guid attributeId, DateTime utcNow)
            => context.GetCharactersWithValidAttributeGrantAsync(["Hunter", "Elf"], attributeId, utcNow);

        Assert.That(await GetAsync(LegendPlugIn.Status.Id, DateTime.UtcNow).ConfigureAwait(false), Is.EquivalentTo(new[] { "Hunter" }));
        Assert.That(await GetAsync(LegendPlugIn.Status.Id, DateTime.UtcNow.AddDays(8)).ConfigureAwait(false), Is.Empty);
        Assert.That(await GetAsync(Stats.IsVip.Id, DateTime.UtcNow).ConfigureAwait(false), Is.Empty);
    }

    private ValueTask<System.Text.Json.Nodes.JsonObject> GrantAsync(string characterName, int days, int vipDays)
        => this._controller.GrantLegendAsync(new DonationLegendRequest(characterName, days, vipDays, "OLD-TEST"), CancellationToken.None);

    private async ValueTask<IList<AccountAttributeGrant>> GetGrantsAsync(string loginName)
    {
        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        return (await context.GetAccountByLoginNameAsync(loginName).ConfigureAwait(false))!.AttributeGrants.ToList();
    }
}
