// <copyright file="DonationFarmReturnTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Api;

using System.Threading;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.FarmReturn;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Web.AdminPanel.API;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests for the return to the hunting grounds as a reward of the <see cref="DonationController"/>.
/// </summary>
[TestFixture]
public class DonationFarmReturnTests
{
    private InMemoryPersistenceContextProvider _persistence = null!;
    private GameConfiguration _configuration = null!;
    private DonationController _controller = null!;
    private Dictionary<string, byte> _online = null!;

    /// <summary>Sets up two offline accounts.</summary>
    /// <returns>The task.</returns>
    [SetUp]
    public async Task SetupAsync()
    {
        this._persistence = new InMemoryPersistenceContextProvider();
        using (var context = this._persistence.CreateNewContext())
        {
            this._configuration = context.CreateNew<GameConfiguration>();
            this._configuration.Attributes.Add(context.CreateNew<AttributeDefinition>(FarmReturnPlugIn.Status.Id, FarmReturnPlugIn.Status.Designation, FarmReturnPlugIn.Status.Description));
        }

        using (var context = this._persistence.CreateNewPlayerContext(this._configuration))
        {
            foreach (var loginName in new[] { "donor", "other" })
            {
                context.CreateNew<Account>().LoginName = loginName;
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

    /// <summary>Only the account of the donor gets it, without an end; a second order is refused, so that the website gives its price back.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task FarmReturnIsUnlockedOnceAsync()
    {
        var result = await this.GrantAsync("donor").ConfigureAwait(false);

        Assert.That((string?)result["loginName"], Is.EqualTo("donor"));
        Assert.That(await this.HasFarmReturnAsync("donor").ConfigureAwait(false), Is.True);
        Assert.That(await this.HasFarmReturnAsync("other").ConfigureAwait(false), Is.False);
        Assert.That(
            async () => await this.GrantAsync("donor").ConfigureAwait(false),
            Throws.InstanceOf<AdminOperationException>().With.Property(nameof(AdminOperationException.Kind)).EqualTo(AdminOperationErrorKind.InvalidInput));
    }

    /// <summary>An account which is in the game gets it later, because the game would save its own state over it.</summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task OnlineAccountGetsItLaterAsync()
    {
        this._online.Add("donor", 0);

        // The website recognizes by this word that it has to send the reward again.
        Assert.That(async () => await this.GrantAsync("donor").ConfigureAwait(false), Throws.InstanceOf<AdminOperationException>().With.Message.Contains("online"));
        Assert.That(await this.HasFarmReturnAsync("donor").ConfigureAwait(false), Is.False);

        this._online.Clear();
        await this.GrantAsync("donor").ConfigureAwait(false);
        Assert.That(await this.HasFarmReturnAsync("donor").ConfigureAwait(false), Is.True);
    }

    /// <summary>Without an account or an order, nothing is given.</summary>
    /// <param name="loginName">The login name.</param>
    /// <param name="reference">The order.</param>
    /// <returns>The task.</returns>
    [TestCase("nobody", "OM-TEST")]
    [TestCase(null, "OM-TEST")]
    [TestCase("donor", null)]
    public async Task IncompleteRequestIsRefusedAsync(string? loginName, string? reference)
    {
        Assert.That(
            async () => await this._controller.GrantFarmReturnAsync(new DonationFarmReturnRequest(loginName, reference), default).ConfigureAwait(false),
            Throws.InstanceOf<AdminOperationException>());
        Assert.That(await this.HasFarmReturnAsync("donor").ConfigureAwait(false), Is.False);
    }

    private ValueTask<System.Text.Json.Nodes.JsonObject> GrantAsync(string loginName)
        => this._controller.GrantFarmReturnAsync(new DonationFarmReturnRequest(loginName, "OM-TEST"), default);

    private async Task<bool> HasFarmReturnAsync(string loginName)
    {
        using var context = this._persistence.CreateNewPlayerContext(this._configuration);
        var account = await context.GetAccountByLoginNameAsync(loginName).ConfigureAwait(false);
        return account!.AttributeGrants.SingleOrDefault(grant => grant.Attribute == FarmReturnPlugIn.Status) is { Value: 1, ValidUntil: null };
    }
}
