// <copyright file="MuHelperTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.MuHelper;
using MUnique.OpenMU.GameLogic.Views.MuHelper;

/// <summary>
/// Tests for the <see cref="MuHelper"/>.
/// </summary>
[TestFixture]
public class MuHelperTests
{
    private const int Level = 391;

    /// <summary>The fee of the first stage: 20 zen per level.</summary>
    private const int Fee = 20 * Level;

    private static readonly TimeSpan MaximumWait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Without enough zen for the fee, the helper stops by itself and the client gets to know it. It can be started
    /// again when there's zen.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task StopsWithoutMoneyAsync()
    {
        var player = await CreatePlayerAsync(TimeSpan.FromMilliseconds(50)).ConfigureAwait(false);
        Assert.That(await player.MuHelper.TryStartAsync().ConfigureAwait(false), Is.True);
        Assert.That(player.Attributes![Stats.IsMuHelperActive], Is.EqualTo(1));

        player.Money = 1;
        await WaitUntilStoppedAsync(player).ConfigureAwait(false);

        Assert.That(player.Attributes[Stats.IsMuHelperActive], Is.EqualTo(0));
        Assert.That(player.Money, Is.EqualTo(1));
        VerifyStopMessage(player, Times.Once());

        player.Money = 1_000_000;
        Assert.That(await player.MuHelper.TryStartAsync().ConfigureAwait(false), Is.True);
        await player.MuHelper.StopAsync().AsTask().WaitAsync(MaximumWait).ConfigureAwait(false);
        VerifyStopMessage(player, Times.Exactly(2));
    }

    /// <summary>
    /// After the zen ran out, the player can still stop the helper and leave the game. Both waited forever, so the
    /// account stayed logged in until the restart of the server.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task PlayerCanLeaveWithoutMoneyAsync()
    {
        var player = await CreatePlayerAsync(TimeSpan.FromMilliseconds(50)).ConfigureAwait(false);
        await player.MuHelper.TryStartAsync().ConfigureAwait(false);
        player.Money = 1;
        await Task.Delay(300).ConfigureAwait(false);

        await player.MuHelper.StopAsync().AsTask().WaitAsync(MaximumWait).ConfigureAwait(false);
        await player.DisconnectAsync().AsTask().WaitAsync(MaximumWait).ConfigureAwait(false);

        Assert.That(player.PlayerState.CurrentState, Is.EqualTo(PlayerState.Finished));
        VerifyStopMessage(player, Times.Once());
    }

    /// <summary>
    /// The player may stop the helper in the moment in which the zen runs out. It ends once, whoever is faster.
    /// </summary>
    /// <returns>The task.</returns>
    [Test]
    public async Task StopsOnceAtTheSameTimeAsync()
    {
        for (var i = 0; i < 40; i++)
        {
            var player = await CreatePlayerAsync(TimeSpan.FromMilliseconds(5)).ConfigureAwait(false);
            player.Money = Fee;
            Assert.That(await player.MuHelper.TryStartAsync().ConfigureAwait(false), Is.True);
            await Task.Delay(i % 10).ConfigureAwait(false);

            await Task.WhenAll(
                Task.Run(async () => await player.MuHelper.StopAsync().ConfigureAwait(false)),
                Task.Run(async () => await player.MuHelper.StopAsync().ConfigureAwait(false)))
                .WaitAsync(MaximumWait)
                .ConfigureAwait(false);
            await WaitUntilStoppedAsync(player).ConfigureAwait(false);

            Assert.That(player.Attributes![Stats.IsMuHelperActive], Is.EqualTo(0));
            await player.DisconnectAsync().AsTask().WaitAsync(MaximumWait).ConfigureAwait(false);
            VerifyStopMessage(player, Times.Once());
        }
    }

    /// <summary>As long as there's enough zen, the fee is taken again and again. The helper goes on without a fee, too.</summary>
    /// <param name="costPerStage">The cost per level.</param>
    /// <returns>The task.</returns>
    [TestCase(20)]
    [TestCase(0)]
    public async Task GoesOnWithMoneyAsync(int costPerStage)
    {
        var player = await CreatePlayerAsync(TimeSpan.FromMilliseconds(50), costPerStage).ConfigureAwait(false);
        await player.MuHelper.TryStartAsync().ConfigureAwait(false);

        await Task.Delay(400).ConfigureAwait(false);

        Assert.That(player.MuHelper.StartedAtUtc, Is.Not.Null);
        VerifyStopMessage(player, Times.Never());
        await player.MuHelper.StopAsync().AsTask().WaitAsync(MaximumWait).ConfigureAwait(false);
        Assert.That(player.MuHelper.StartedAtUtc, Is.Null);
        VerifyStopMessage(player, Times.Once());
        var paid = 1_000_000 - player.Money;
        Assert.That(paid % Math.Max(1, costPerStage * Level), Is.Zero);
        Assert.That(paid, costPerStage == 0 ? Is.Zero : Is.GreaterThan(Fee), "The start and at least one interval.");
    }

    private static async ValueTask<Player> CreatePlayerAsync(TimeSpan payInterval, int costPerStage = 20)
    {
        var gameContext = GameContextTestHelper.CreateGameContext();
        gameContext.FeaturePlugIns.GetPlugIn<MuHelperFeaturePlugIn>()!.Configuration = new MuHelperConfiguration
        {
            PayInterval = payInterval,
            CostPerStage = [costPerStage],
        };
        var player = await PlayerTestHelper.CreatePlayerAsync(gameContext).ConfigureAwait(false);
        player.Attributes![Stats.Level] = Level;
        player.Money = 1_000_000;
        return player;
    }

    private static async Task WaitUntilStoppedAsync(Player player)
    {
        for (var i = 0; i < 100 && player.MuHelper.StartedAtUtc is not null; i++)
        {
            await Task.Delay(20).ConfigureAwait(false);
        }

        Assert.That(player.MuHelper.StartedAtUtc, Is.Null);

        // The message to the client follows.
        await Task.Delay(50).ConfigureAwait(false);
    }

    private static void VerifyStopMessage(Player player, Times times)
        => Mock.Get(player.ViewPlugIns.GetPlugIn<IMuHelperStatusUpdatePlugIn>()!).Verify(p => p.StopAsync(), times);
}
