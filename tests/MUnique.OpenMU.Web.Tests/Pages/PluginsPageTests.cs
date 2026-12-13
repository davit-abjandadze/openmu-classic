// <copyright file="PluginsPageTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests.Pages;

using System.Threading;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration;
using MUnique.OpenMU.GameLogic.ItemExchange;
using MUnique.OpenMU.GameLogic.PlugIns.ItemRegistration;
using MUnique.OpenMU.GameLogic.PvP;
using MUnique.OpenMU.Persistence;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.AdminPanel.Pages;
using MUnique.OpenMU.Web.Shared.Components.Modal;
using MUnique.OpenMU.Web.Shared.Components.Toast;
using MUnique.OpenMU.Web.Shared.Models;
using MUnique.OpenMU.Web.Shared.Services;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Exercises the plugin list through its search inputs.
/// </summary>
[TestFixture]
public class PluginsPageTests
{
    /// <summary>
    /// Typing the first letter must render matching plugins even when they have no display metadata.
    /// </summary>
    [Test]
    public void SearchIncludesPluginsWithoutDisplayNames()
    {
        var persistence = new InMemoryPersistenceContextProvider();
        using var context = persistence.CreateNewContext();
        var game = context.CreateNew<GameConfiguration>();
        foreach (var type in new[] { typeof(ItemRegistrationFeaturePlugIn), typeof(ItemExchangeChatCommandPlugIn), typeof(OlympiadPlugIn) })
        {
            var configuration = context.CreateNew<PlugInConfiguration>();
            configuration.TypeId = type.GUID;
            game.PlugInConfigurations.Add(configuration);
        }

        var source = new Mock<IDataSource<GameConfiguration>>();
        source.Setup(s => s.GetOwnerAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(game);
        var manager = new PlugInManager([], NullLoggerFactory.Instance, null, null);
        var writes = new PluginWriteOperations(persistence, source.Object, manager, AdminOperationTestServices.CreateExecutor(), new AdminChangeConfirmation(TimeProvider.System), new AdminWriteSettings());
        var controller = new PlugInController(source.Object, Mock.Of<IModalService>(), persistence, writes, Mock.Of<IToastService>());
        using var renderer = new BunitContext();
        renderer.Services.AddSingleton(controller);
        renderer.Services.AddSingleton<IDataService<PlugInConfigurationViewItem>>(controller);
        renderer.Services.AddSingleton<NavigationHistory>();
        var page = renderer.Render<Plugins>();
        var search = page.Find("input[type=search]");
        search.Input("e");
        Assert.That(page.FindAll("tbody tr td:nth-child(2)").Select(cell => cell.TextContent.Trim()), Does.Contain(nameof(ItemRegistrationFeaturePlugIn)));
        search.Input("ex");
        search.Input("exc");
        Assert.That(page.Find("tbody").TextContent, Does.Contain(nameof(ItemExchangeChatCommandPlugIn)));
        search.Input("oly");
        Assert.That(page.Find("tbody").TextContent, Does.Contain(nameof(OlympiadPlugIn)));
        search.Input(string.Empty);
        Assert.That(page.FindAll("tbody tr"), Has.Count.EqualTo(3));
    }
}
