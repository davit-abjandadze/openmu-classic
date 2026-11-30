// <copyright file="AccountServiceVipTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests;

using System.Threading;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Web.Shared.Components.Modal;
using MUnique.OpenMU.Web.Shared.Components.Toast;
using MUnique.OpenMU.Web.Shared.Services;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests for the VIP status in the account list of the <see cref="AccountService"/>.
/// </summary>
[TestFixture]
public class AccountServiceVipTests
{
    private static readonly DateTime Now = DateTime.UtcNow;

    private AccountService _service = null!;

    /// <summary>
    /// Sets up accounts with a valid, an expired, a permanent and no VIP status.
    /// </summary>
    /// <returns>The task.</returns>
    [SetUp]
    public async Task SetupAsync()
    {
        var provider = new InMemoryPersistenceContextProvider();
        GameConfiguration config;
        AttributeDefinition vip;
        using (var configContext = provider.CreateNewContext())
        {
            config = configContext.CreateNew<GameConfiguration>();
            vip = configContext.CreateNew<AttributeDefinition>();
            vip.Id = Stats.IsVip.Id;
            vip.Designation = Stats.IsVip.Designation;
            config.Attributes.Add(vip);
        }

        var playerContext = provider.CreateNewPlayerContext(config);
        void AddAccount(string loginName, params DateTime?[] grantEnds)
        {
            var account = playerContext.CreateNew<Account>();
            account.LoginName = loginName;
            foreach (var end in grantEnds)
            {
                var grant = playerContext.CreateNew<AccountAttributeGrant>();
                grant.Attribute = vip;
                grant.Value = 1;
                grant.ValidUntil = end;
                account.AttributeGrants.Add(grant);
            }
        }

        AddAccount("alpha", Now.AddDays(10), Now.AddDays(-5));
        AddAccount("beta", Now.AddDays(-1));
        AddAccount("delta", [null]);
        AddAccount("gamma");
        await playerContext.SaveChangesAsync().ConfigureAwait(false);

        var dataSource = new Mock<IDataSource<Account>>();
        dataSource.Setup(d => d.GetContextAsync(It.IsAny<CancellationToken>())).ReturnsAsync(playerContext);
        this._service = new AccountService(dataSource.Object, Mock.Of<IModalService>(), AdminOperationTestServices.CreateExecutor(), Mock.Of<IToastService>());
    }

    /// <summary>
    /// Disposes the service.
    /// </summary>
    [TearDown]
    public void TearDown() => this._service.Dispose();

    /// <summary>
    /// All accounts are listed, and the valid VIP statuses of them are known with their latest end.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task ListShowsValidVipStatusesAsync()
    {
        var accounts = await this._service.GetAsync(0, 10).ConfigureAwait(false);

        Assert.That(accounts.Select(a => a.LoginName), Is.EqualTo(new[] { "alpha", "beta", "delta", "gamma" }));
        Assert.That(this._service.VipEnds.Keys, Is.EquivalentTo(new[] { "alpha", "delta" }));
        Assert.That(this._service.VipEnds["alpha"], Is.EqualTo(Now.AddDays(10)));
        Assert.That(this._service.VipEnds["delta"], Is.Null);
    }

    /// <summary>
    /// With the VIP filter, only accounts with a valid VIP status are listed, also together with the search term.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task VipFilterListsOnlyVipsAsync()
    {
        this._service.OnlyVip = true;
        var vips = await this._service.GetAsync(0, 10).ConfigureAwait(false);
        Assert.That(vips.Select(a => a.LoginName), Is.EqualTo(new[] { "alpha", "delta" }));

        this._service.SearchFilter = "DEL";
        var searched = await this._service.GetAsync(0, 10).ConfigureAwait(false);
        Assert.That(searched.Select(a => a.LoginName), Is.EqualTo(new[] { "delta" }));
    }
}
