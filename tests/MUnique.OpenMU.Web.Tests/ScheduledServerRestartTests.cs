// <copyright file="ScheduledServerRestartTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Web.Tests;

using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Persistence.AdminAuth;
using MUnique.OpenMU.Web.AdminPanel.Operations;
using MUnique.OpenMU.Web.AdminPanel.Services;
using MUnique.OpenMU.Web.Tests.Dashboard;
using MUnique.OpenMU.Web.Tests.Mcp;

/// <summary>
/// Tests for the <see cref="ScheduledServerRestart"/>, which announces a restart and asks the host to carry it out.
/// </summary>
[TestFixture]
public class ScheduledServerRestartTests
{
    private readonly List<string> _announcements = [];
    private ManualTimeProvider _time = null!;
    private string _directory = null!;
    private ScheduledServerRestart _restart = null!;
    private DateTimeOffset _start;

    private string RequestPath => Path.Combine(this._directory, ScheduledServerRestart.RequestFileName);

    private string FailurePath => Path.Combine(this._directory, ScheduledServerRestart.FailureFileName);

    /// <summary>
    /// Creates the restart with a game server which records the announcements, and an empty request directory.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this._announcements.Clear();
        this._time = new ManualTimeProvider();
        this._start = this._time.UtcNow;
        this._directory = Path.Combine(Path.GetTempPath(), "openmu-restart-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(this._directory);
        this._restart = this.CreateRestart(this._directory);
    }

    /// <summary>
    /// Removes the request directory.
    /// </summary>
    [TearDown]
    public void TearDown()
    {
        this._restart.Dispose();
        Directory.Delete(this._directory, true);
    }

    /// <summary>
    /// The restart is announced when it's scheduled, again at 3 and 1 minutes, 30 and 10 seconds,
    /// and the host is asked for it when the countdown is over.
    /// </summary>
    [Test]
    public async Task CountdownAnnouncesTheRestartAndAsksTheHostAsync()
    {
        Assert.That(await this._restart.ScheduleAsync("admin", default).ConfigureAwait(false), Is.True);
        Assert.That(this._restart.Status.State, Is.EqualTo(ServerRestartState.CountingDown));
        Assert.That(this._restart.Status.RestartAt, Is.EqualTo(this._start.AddMinutes(5)));

        foreach (var seconds in new[] { 60, 120, 150, 240, 241, 270, 290, 299 })
        {
            await this.TickAtAsync(seconds).ConfigureAwait(false);
        }

        Assert.That(File.Exists(this.RequestPath), Is.False);
        await this.TickAtAsync(300).ConfigureAwait(false);

        Assert.That(this._announcements, Is.EqualTo(new[]
        {
            "Server restart in 5 minutes.",
            "Server restart in 3 minutes.",
            "Server restart in 1 minute.",
            "Server restart in 30 seconds.",
            "Server restart in 10 seconds.",
            "The server restarts now. Please log in again in a minute.",
        }));
        Assert.That(this._restart.Status.State, Is.EqualTo(ServerRestartState.Restarting));
        Assert.That(File.Exists(this.RequestPath), Is.True);
        Assert.That(File.ReadAllText(this.RequestPath), Does.Contain("\"requestedBy\":\"admin\""));
        Assert.That(File.Exists(this.RequestPath + ".tmp"), Is.False);
    }

    /// <summary>
    /// When the countdown wasn't checked for a while, only the latest of the passed marks is announced.
    /// </summary>
    [Test]
    public async Task LateTickAnnouncesOnlyTheLatestMarkAsync()
    {
        await this._restart.ScheduleAsync("admin", default).ConfigureAwait(false);
        await this.TickAtAsync(285).ConfigureAwait(false);

        Assert.That(this._announcements, Is.EqualTo(new[] { "Server restart in 5 minutes.", "Server restart in 30 seconds." }));
    }

    /// <summary>
    /// A canceled countdown tells the players and never asks the host.
    /// </summary>
    [Test]
    public async Task CanceledRestartDoesNotAskTheHostAsync()
    {
        await this._restart.ScheduleAsync("admin", default).ConfigureAwait(false);
        Assert.That(await this._restart.CancelAsync("admin", default).ConfigureAwait(false), Is.True);
        await this.TickAtAsync(300).ConfigureAwait(false);

        Assert.That(this._announcements, Is.EqualTo(new[] { "Server restart in 5 minutes.", "The server restart is canceled." }));
        Assert.That(this._restart.Status.State, Is.EqualTo(ServerRestartState.Idle));
        Assert.That(File.Exists(this.RequestPath), Is.False);
        Assert.That(await this._restart.CancelAsync("admin", default).ConfigureAwait(false), Is.False);
    }

    /// <summary>
    /// A second restart can't be scheduled while one counts down.
    /// </summary>
    [Test]
    public async Task SecondRestartIsRefusedAsync()
    {
        await this._restart.ScheduleAsync("admin", default).ConfigureAwait(false);

        Assert.That(await this._restart.ScheduleAsync("other", default).ConfigureAwait(false), Is.False);
        Assert.That(this._restart.Status.RequestedBy, Is.EqualTo("admin"));
        Assert.That(this._announcements, Has.Count.EqualTo(1));
    }

    /// <summary>
    /// Without the directory of the helper, nothing is announced.
    /// </summary>
    /// <param name="directory">The configured directory.</param>
    [TestCase(null)]
    [TestCase("")]
    [TestCase("missing")]
    public void RestartWithoutHelperDirectoryIsRefused(string? directory)
    {
        using var restart = this.CreateRestart(directory == "missing" ? Path.Combine(this._directory, "missing") : directory);

        Assert.That(restart.IsAvailable, Is.EqualTo(directory == "missing"));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await restart.ScheduleAsync("admin", default).ConfigureAwait(false));
        Assert.That(this._announcements, Is.Empty);
    }

    /// <summary>
    /// Leftovers of an earlier attempt are removed when a restart is scheduled.
    /// </summary>
    [Test]
    public async Task OldRequestFilesAreRemovedAsync()
    {
        await File.WriteAllTextAsync(this.RequestPath, "{}").ConfigureAwait(false);
        await File.WriteAllTextAsync(this.FailurePath, "old").ConfigureAwait(false);

        await this._restart.ScheduleAsync("admin", default).ConfigureAwait(false);
        await this.TickAtAsync(299).ConfigureAwait(false);

        Assert.That(File.Exists(this.RequestPath), Is.False);
        Assert.That(File.Exists(this.FailurePath), Is.False);
        Assert.That(this._restart.Status.State, Is.EqualTo(ServerRestartState.CountingDown));
    }

    /// <summary>
    /// When the helper doesn't pick up the request, it's withdrawn and the restart is postponed.
    /// </summary>
    [Test]
    public async Task RequestIsWithdrawnWhenTheHostDoesNotRespondAsync()
    {
        await this.RunCountdownAsync().ConfigureAwait(false);
        await this.TickAtAsync(329).ConfigureAwait(false);
        Assert.That(this._restart.Status.State, Is.EqualTo(ServerRestartState.Restarting));

        await this.TickAtAsync(330).ConfigureAwait(false);

        Assert.That(this._restart.Status.State, Is.EqualTo(ServerRestartState.Idle));
        Assert.That(this._restart.Status.Failure, Is.EqualTo(ServerRestartFailure.HostDidNotRespond));
        Assert.That(File.Exists(this.RequestPath), Is.False);
        Assert.That(this._announcements[^1], Is.EqualTo("The server restart is postponed."));
    }

    /// <summary>
    /// The reason of the helper is shown, when it couldn't restart the server.
    /// </summary>
    [Test]
    public async Task FailureOfTheHostIsReportedAsync()
    {
        await this.RunCountdownAsync().ConfigureAwait(false);
        File.Delete(this.RequestPath);
        await this.TickAtAsync(310).ConfigureAwait(false);
        Assert.That(this._restart.Status.State, Is.EqualTo(ServerRestartState.Restarting));

        await File.WriteAllTextAsync(this.FailurePath, "The backup of the database failed.\n").ConfigureAwait(false);
        await this.TickAtAsync(311).ConfigureAwait(false);

        Assert.That(this._restart.Status.State, Is.EqualTo(ServerRestartState.Idle));
        Assert.That(this._restart.Status.Failure, Is.EqualTo(ServerRestartFailure.HostFailed));
        Assert.That(this._restart.Status.FailureDetail, Is.EqualTo("The backup of the database failed."));
        Assert.That(File.Exists(this.FailurePath), Is.False);
        Assert.That(this._announcements[^1], Is.EqualTo("The server restart is postponed."));
    }

    /// <summary>
    /// When the helper picked up the request, but the server keeps running, the panel says so.
    /// </summary>
    [Test]
    public async Task ServerWhichKeepsRunningIsReportedAsync()
    {
        await this.RunCountdownAsync().ConfigureAwait(false);
        File.Delete(this.RequestPath);
        await this.TickAtAsync(301).ConfigureAwait(false);
        await this.TickAtAsync(600).ConfigureAwait(false);
        Assert.That(this._restart.Status.State, Is.EqualTo(ServerRestartState.Restarting));

        await this.TickAtAsync(601).ConfigureAwait(false);

        Assert.That(this._restart.Status.Failure, Is.EqualTo(ServerRestartFailure.HostDidNotRestart));
        Assert.That(this._restart.Status.State, Is.EqualTo(ServerRestartState.Idle));
    }

    /// <summary>
    /// After a failed attempt, the restart can be scheduled again.
    /// </summary>
    [Test]
    public async Task RestartCanBeScheduledAgainAfterAFailureAsync()
    {
        await this.RunCountdownAsync().ConfigureAwait(false);
        await this.TickAtAsync(330).ConfigureAwait(false);

        Assert.That(await this._restart.ScheduleAsync("admin", default).ConfigureAwait(false), Is.True);
        Assert.That(this._restart.Status.Failure, Is.EqualTo(ServerRestartFailure.None));
    }

    /// <summary>
    /// Only administrators may schedule the restart, and the audited operation reports a running one as conflict.
    /// </summary>
    [Test]
    public async Task OperationNeedsAnAdministratorAsync()
    {
        var operatorOperations = new ServerRestartOperations(this._restart, AdminOperationTestServices.CreateExecutor(actor: () => new AdminActor("id", "operator", "panel", [AdminRoles.Operator])));
        var forbidden = Assert.ThrowsAsync<AdminOperationException>(async () => await operatorOperations.ScheduleRestartAsync(default).ConfigureAwait(false));
        Assert.That(forbidden!.Kind, Is.EqualTo(AdminOperationErrorKind.Forbidden));
        Assert.That(this._announcements, Is.Empty);

        var adminOperations = new ServerRestartOperations(this._restart, AdminOperationTestServices.CreateExecutor());
        await adminOperations.ScheduleRestartAsync(default).ConfigureAwait(false);
        Assert.That(this._restart.Status.RequestedBy, Is.EqualTo("test-admin"));

        var conflict = Assert.ThrowsAsync<AdminOperationException>(async () => await adminOperations.ScheduleRestartAsync(default).ConfigureAwait(false));
        Assert.That(conflict!.Kind, Is.EqualTo(AdminOperationErrorKind.Conflict));
    }

    private ScheduledServerRestart CreateRestart(string? directory)
    {
        var gameServer = new Mock<IGameServer>();
        gameServer.SetupGet(s => s.ServerState).Returns(ServerState.Started);
        gameServer.Setup(s => s.SendGlobalMessageAsync(It.IsAny<string>(), MessageType.GoldenCenter))
            .Callback<string, MessageType>((message, _) => this._announcements.Add(message))
            .Returns(ValueTask.CompletedTask);
        var stoppedServer = new Mock<IGameServer>();
        stoppedServer.SetupGet(s => s.ServerState).Returns(ServerState.Stopped);
        var provider = new Mock<IServerProvider>();
        provider.SetupGet(p => p.Servers).Returns(new List<IManageableServer> { gameServer.Object, stoppedServer.Object });

        // The loop never ticks during a test; the tests tick by hand.
        return new ScheduledServerRestart(provider.Object, new ServerRestartSettings { RequestDirectory = directory }, this._time, NullLogger<ScheduledServerRestart>.Instance)
        {
            LoopInterval = TimeSpan.FromHours(1),
        };
    }

    private async Task RunCountdownAsync()
    {
        await this._restart.ScheduleAsync("admin", default).ConfigureAwait(false);
        await this.TickAtAsync(300).ConfigureAwait(false);
        Assert.That(this._restart.Status.State, Is.EqualTo(ServerRestartState.Restarting));
    }

    private async Task TickAtAsync(int secondsAfterStart)
    {
        this._time.UtcNow = this._start.AddSeconds(secondsAfterStart);
        await this._restart.TickAsync(default).ConfigureAwait(false);
    }
}
