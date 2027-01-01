// <copyright file="VipIconPlugInTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using Moq;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Attributes;
using MUnique.OpenMU.GameLogic.PlugIns;
using MUnique.OpenMU.GameServer.RemoteView.World;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests for the <see cref="VipIconPlugIn"/>.
/// </summary>
[TestFixture]
public class VipIconPlugInTest
{
    /// <summary>A VIP sees the icon with the remaining time, also next to the one of the PvE buff.</summary>
    [Test]
    public async Task IconWithTimeAsync()
    {
        var player = await CreatePlayerAsync(DateTime.UtcNow.AddDays(30)).ConfigureAwait(false);

        await new VipIconPlugIn().ObjectAddedToMapAsync(player.CurrentMap!, player).ConfigureAwait(false);
        await new PveBuffPlugIn().ObjectAddedToMapAsync(player.CurrentMap!, player).ConfigureAwait(false);

        Assert.That(player.MagicEffectList.TryGetEffect(PveBuffPlugIn.EffectNumber, out _), Is.True);
        Assert.That(player.MagicEffectList.TryGetEffect(VipIconPlugIn.EffectNumber, out var effect), Is.True);
        Assert.That(effect!.TimeLeft.TotalDays, Is.EqualTo(30).Within(0.1));
        Assert.That(effect.PowerUpElements, Is.Empty);
        Assert.That(effect.Definition.InformObservers, Is.False);

        var (viewer, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer();
        await new DeActivateMagicEffectPlugIn(viewer).ActivateMagicEffectAsync(effect, viewer).ConfigureAwait(false);
        var packet = (EffectItemConsumption)output.ToArray().AsMemory();
        Assert.That(packet.MagicEffectNumber, Is.EqualTo(VipIconPlugIn.EffectNumber));
        Assert.That(packet.RemainingSeconds, Is.EqualTo((uint)TimeSpan.FromDays(30).TotalSeconds).Within(60));
    }

    /// <summary>A status which doesn't end has an icon without a time.</summary>
    [Test]
    public async Task IconWithoutTimeAsync()
    {
        var player = await CreatePlayerAsync(null).ConfigureAwait(false);

        await new VipIconPlugIn().ObjectAddedToMapAsync(player.CurrentMap!, player).ConfigureAwait(false);

        Assert.That(player.MagicEffectList.TryGetEffect(VipIconPlugIn.EffectNumber, out var effect), Is.True);
        var (viewer, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer();
        await new DeActivateMagicEffectPlugIn(viewer).ActivateMagicEffectAsync(effect!, viewer).ConfigureAwait(false);
        Assert.That(output.Length, Is.EqualTo(MagicEffectStatus.Length));
        Assert.That(((MagicEffectStatus)output.ToArray().AsMemory()).EffectId, Is.EqualTo(VipIconPlugIn.EffectNumber));
    }

    /// <summary>There is no icon after the end of the status.</summary>
    [Test]
    public async Task NoIconAfterTheEndAsync()
    {
        var player = await CreatePlayerAsync(DateTime.UtcNow.AddMinutes(-1)).ConfigureAwait(false);

        await new VipIconPlugIn().ObjectAddedToMapAsync(player.CurrentMap!, player).ConfigureAwait(false);

        Assert.That(player.MagicEffectList.TryGetEffect(VipIconPlugIn.EffectNumber, out _), Is.False);
    }

    /// <summary>The effect of an item with the same number has its own meaning, so it stays.</summary>
    [Test]
    public async Task OtherEffectStaysAsync()
    {
        var player = await CreatePlayerAsync(DateTime.UtcNow.AddDays(7)).ConfigureAwait(false);
        var honor = new MagicEffect(TimeSpan.FromHours(1), new BasicModel.MagicEffectDefinition { Number = VipIconPlugIn.EffectNumber });
        await player.MagicEffectList.AddEffectAsync(honor).ConfigureAwait(false);

        await new VipIconPlugIn().ObjectAddedToMapAsync(player.CurrentMap!, player).ConfigureAwait(false);

        Assert.That(player.MagicEffectList.TryGetEffect(VipIconPlugIn.EffectNumber, out var effect), Is.True);
        Assert.That(effect, Is.SameAs(honor));
        Assert.That(honor.IsDisposed, Is.False);
    }

    /// <summary>The timer of an effect takes durations which are longer than it can run.</summary>
    /// <param name="days">The days of the effect.</param>
    [TestCase(30)]
    [TestCase(49)]
    [TestCase(1000)]
    public async Task LongEffectsDoNotEndAtOnceAsync(int days)
    {
        var effect = new MagicEffect(TimeSpan.FromDays(days), new BasicModel.MagicEffectDefinition { Number = 1 });
        effect.ResetTimer();
        await Task.Delay(50).ConfigureAwait(false);

        Assert.That(effect.IsDisposed, Is.False);
        Assert.That(effect.TimeLeft.TotalDays, Is.EqualTo(days).Within(0.1));
        await effect.DisposeAsync().ConfigureAwait(false);
    }

    private static async Task<Player> CreatePlayerAsync(DateTime? vipUntil)
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        player.CurrentMap = await player.GameContext.GetMapAsync(0).ConfigureAwait(false);
        Mock.Get(player.Account!).Setup(a => a.AttributeGrants).Returns(
        [
            new BasicModel.AccountAttributeGrant { Attribute = Stats.IsVip, Value = 1, ValidUntil = vipUntil },
            new BasicModel.AccountAttributeGrant { Attribute = PveBuffPlugIn.Status, Value = 1, ValidUntil = DateTime.UtcNow.AddDays(7) },
        ]);
        return player;
    }
}
