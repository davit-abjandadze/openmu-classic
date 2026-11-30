// <copyright file="VipStatusPageTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Pages;

using System.Globalization;
using System.Threading;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using MUnique.OpenMU.AttributeSystem;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.DataModel.Entities;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.AdminPanel.Pages;
using MUnique.OpenMU.Web.AdminPanel.Properties;
using MUnique.OpenMU.Web.Shared.Components.Toast;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests for the <see cref="VipStatus"/> page.
/// </summary>
[TestFixture]
[NonParallelizable]
public class VipStatusPageTests
{
    private BunitContext _context = null!;

    private Mock<IToastService> _toastService = null!;

    private CultureInfo _previousUiCulture = null!;

    /// <summary>
    /// Sets up the test context with an account which isn't a VIP.
    /// </summary>
    /// <returns>The task.</returns>
    [SetUp]
    public async Task SetupAsync()
    {
        this._previousUiCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        var persistenceContextProvider = new InMemoryPersistenceContextProvider();
        GameConfiguration config;
        using (var configContext = persistenceContextProvider.CreateNewContext())
        {
            config = configContext.CreateNew<GameConfiguration>();
            var vip = configContext.CreateNew<AttributeDefinition>();
            vip.Id = Stats.IsVip.Id;
            vip.Designation = Stats.IsVip.Designation;
            config.Attributes.Add(vip);
        }

        using (var context = persistenceContextProvider.CreateNewPlayerContext(config))
        {
            var account = context.CreateNew<Account>();
            account.LoginName = "buyer";
            await context.SaveChangesAsync().ConfigureAwait(false);
        }

        var gameConfigurationSource = new Mock<IDataSource<GameConfiguration>>();
        gameConfigurationSource
            .Setup(s => s.GetOwnerAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(config);
        var loginServer = new Mock<ILoginServer>();
        loginServer.Setup(l => l.GetSnapshotAsync()).ReturnsAsync(new Dictionary<string, byte>());
        this._toastService = new Mock<IToastService>();

        this._context = new BunitContext();
        this._context.Services.AddSingleton<IPersistenceContextProvider>(persistenceContextProvider);
        this._context.Services.AddSingleton(gameConfigurationSource.Object);
        this._context.Services.AddSingleton(new AccountWriteOperations(persistenceContextProvider, gameConfigurationSource.Object, loginServer.Object, AdminOperationTestServices.CreateExecutor()));
        this._context.Services.AddSingleton(this._toastService.Object);
        this._context.Services.AddSingleton(Mock.Of<ILogger<VipStatus>>());
        this._context.ComponentFactories.AddStub<MUnique.OpenMU.Web.Shared.Components.Breadcrumb>();
    }

    /// <summary>
    /// Restores the culture and disposes the test context.
    /// </summary>
    [TearDown]
    public void Teardown()
    {
        this._context.Dispose();
        CultureInfo.CurrentUICulture = this._previousUiCulture;
    }

    /// <summary>
    /// A granted VIP status is shown with its end, and can be ended again.
    /// </summary>
    [Test]
    public void GrantedVipIsShownAndCanBeEnded()
    {
        var cut = this._context.Render<VipStatus>(parameters => parameters.Add(p => p.LoginName, "buyer"));
        cut.WaitForAssertion(() => Assert.That(cut.Markup, Does.Contain(Resources.VipNotActive)));

        cut.Find("#days").Change("30");
        cut.Find("#reason").Change("Bought VIP");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.That(cut.Markup, Does.Contain(string.Format(Resources.VipActiveUntil, string.Empty).Trim())));
        this._toastService.Verify(t => t.ShowSuccess(Resources.VipGranted), Times.Once);

        cut.Find("#reason").Change("Refunded");
        cut.Find("button.btn-danger").Click();

        cut.WaitForAssertion(() => Assert.That(cut.Markup, Does.Contain(Resources.VipNotActive)));
        this._toastService.Verify(t => t.ShowSuccess(Resources.VipRevoked), Times.Once);
    }

    /// <summary>
    /// Without a reason, nothing is granted.
    /// </summary>
    [Test]
    public void MissingReasonIsNotGranted()
    {
        var cut = this._context.Render<VipStatus>(parameters => parameters.Add(p => p.LoginName, "buyer"));
        cut.WaitForAssertion(() => Assert.That(cut.Markup, Does.Contain(Resources.VipNotActive)));

        cut.Find("form").Submit();

        this._toastService.Verify(t => t.ShowSuccess(It.IsAny<string>()), Times.Never);
        Assert.That(cut.Markup, Does.Contain(Resources.VipNotActive));
    }
}
