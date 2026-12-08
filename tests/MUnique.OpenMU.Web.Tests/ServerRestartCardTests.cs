// <copyright file="ServerRestartCardTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests;

using System.IO;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Auth;
using MUnique.OpenMU.Web.AdminPanel.Components;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.AdminPanel.Services;
using MUnique.OpenMU.Web.Shared.Components.Toast;
using MUnique.OpenMU.Web.Tests.Dashboard;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests for the <see cref="ServerRestartCard"/> of the servers page.
/// </summary>
[TestFixture]
public class ServerRestartCardTests
{
    private string _directory = null!;

    /// <summary>
    /// Creates the directory which the helper of the host would watch.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._directory = Path.Combine(Path.GetTempPath(), "openmu-restart-card-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(this._directory);
    }

    /// <summary>
    /// Removes the directory.
    /// </summary>
    [TearDown]
    public void TearDown()
    {
        Directory.Delete(this._directory, true);
    }

    /// <summary>
    /// An administrator schedules the restart after the confirmation, sees the countdown and cancels it again.
    /// </summary>
    [Test]
    public void AdministratorSchedulesAndCancelsTheRestart()
    {
        using var context = this.CreateContext(this._directory, AdminPolicies.Administrator);
        context.JSInterop.Setup<bool>("confirm", _ => true).SetResult(true);
        var card = context.Render<ServerRestartCard>();

        card.Find("button.btn-danger").Click();

        card.WaitForAssertion(() => Assert.That(card.Find("strong").TextContent, Is.EqualTo("Restart in 5:00, scheduled by test-admin.")));
        Assert.That(context.Services.GetRequiredService<ScheduledServerRestart>().Status.State, Is.EqualTo(ServerRestartState.CountingDown));

        card.Find("button.btn-secondary").Click();

        card.WaitForAssertion(() => Assert.That(card.FindAll("button.btn-danger"), Has.Count.EqualTo(1)));
        Assert.That(context.Services.GetRequiredService<ScheduledServerRestart>().Status.State, Is.EqualTo(ServerRestartState.Idle));
    }

    /// <summary>
    /// Without the confirmation, nothing is scheduled.
    /// </summary>
    [Test]
    public void DeclinedConfirmationSchedulesNothing()
    {
        using var context = this.CreateContext(this._directory, AdminPolicies.Administrator);
        context.JSInterop.Setup<bool>("confirm", _ => true).SetResult(false);
        var card = context.Render<ServerRestartCard>();

        card.Find("button.btn-danger").Click();

        Assert.That(context.Services.GetRequiredService<ScheduledServerRestart>().Status.State, Is.EqualTo(ServerRestartState.Idle));
    }

    /// <summary>
    /// Operators and hosts without the helper don't get the card.
    /// </summary>
    /// <param name="isConfigured">If set to <c>true</c>, the helper directory is configured.</param>
    /// <param name="policy">The policy which the user fulfills.</param>
    [TestCase(true, nameof(AdminRole.Operator))]
    [TestCase(false, nameof(AdminRole.Administrator))]
    public void CardIsHidden(bool isConfigured, string policy)
    {
        using var context = this.CreateContext(isConfigured ? this._directory : null, policy == nameof(AdminRole.Administrator) ? AdminPolicies.Administrator : AdminPolicies.Operator);
        var card = context.Render<ServerRestartCard>();

        Assert.That(card.FindAll("button"), Is.Empty);
    }

    private BunitContext CreateContext(string? directory, string policy)
    {
        var context = new BunitContext();
        var authorization = context.AddAuthorization();
        authorization.SetAuthorized("test-admin");
        authorization.SetPolicies(policy);

        var gameServer = new Mock<IGameServer>();
        gameServer.SetupGet(s => s.ServerState).Returns(ServerState.Started);
        var provider = new Mock<IServerProvider>();
        provider.SetupGet(p => p.Servers).Returns(new List<IManageableServer> { gameServer.Object });
        var time = new ManualTimeProvider();
        var restart = new ScheduledServerRestart(provider.Object, new ServerRestartSettings { RequestDirectory = directory }, time, NullLogger<ScheduledServerRestart>.Instance)
        {
            LoopInterval = TimeSpan.FromHours(1),
        };

        context.Services.AddSingleton(restart);
        context.Services.AddSingleton(new ServerRestartOperations(restart, AdminOperationTestServices.CreateExecutor()));
        context.Services.AddSingleton<TimeProvider>(time);
        context.Services.AddSingleton(Mock.Of<IToastService>());
        return context;
    }
}
