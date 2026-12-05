// <copyright file="MuHelperSettingsSerializerTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.GameLogic.MuHelper;
using MUnique.OpenMU.GameServer.RemoteView.MuHelper;

/// <summary>
/// Tests for the <see cref="MuHelperSettingsSerializer"/>.
/// </summary>
[TestFixture]
public class MuHelperSettingsSerializerTest
{
    private const int HelperFlagsOffset = 29;

    /// <summary>
    /// Each party auto-accept flag of the helper flags byte is read on its own.
    /// </summary>
    /// <param name="flags">The value of the helper flags byte.</param>
    /// <param name="friend">The expected value of <see cref="IMuHelperSettings.AutoAcceptFriend"/>.</param>
    /// <param name="guild">The expected value of <see cref="IMuHelperSettings.AutoAcceptGuild"/>.</param>
    /// <param name="anyone">The expected value of <see cref="IMuHelperSettings.AutoAcceptAnyone"/>.</param>
    [TestCase(0b0000_0000, false, false, false)]
    [TestCase(0b0000_0010, true, false, false)]
    [TestCase(0b0000_0100, false, true, false)]
    [TestCase(0b0001_0000, false, false, true)]
    [TestCase(0b0001_0110, true, true, true)]
    public void ReadsAutoAcceptFlags(int flags, bool friend, bool guild, bool anyone)
    {
        var blob = new byte[257];
        blob[HelperFlagsOffset] = (byte)flags;

        var settings = MuHelperSettingsSerializer.TryDeserialize(blob);

        Assert.That(settings, Is.Not.Null);
        Assert.That(settings!.AutoAcceptFriend, Is.EqualTo(friend));
        Assert.That(settings.AutoAcceptGuild, Is.EqualTo(guild));
        Assert.That(settings.AutoAcceptAnyone, Is.EqualTo(anyone));
    }
}
