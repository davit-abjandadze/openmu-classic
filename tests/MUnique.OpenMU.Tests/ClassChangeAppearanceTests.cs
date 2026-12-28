// <copyright file="ClassChangeAppearanceTests.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MUnique.OpenMU.DataModel.Configuration.Quests;
using MUnique.OpenMU.GameLogic;
using MUnique.OpenMU.GameLogic.Views;
using MUnique.OpenMU.GameServer;
using MUnique.OpenMU.GameServer.RemoteView;
using MUnique.OpenMU.GameServer.RemoteView.Quest;
using MUnique.OpenMU.Interfaces;
using MUnique.OpenMU.Network.Packets.ServerToClient;
using MUnique.OpenMU.Persistence.InMemory;
using MUnique.OpenMU.PlugIns;
using BasicModel = MUnique.OpenMU.Persistence.BasicModel;

/// <summary>
/// Tests what the game clients are told about the class of a character which evolved by a quest.
/// </summary>
[TestFixture]
public class ClassChangeAppearanceTests
{
    private const byte SoulMaster = 2;
    private const byte BladeKnight = 6;

    /// <summary>
    /// Another player who sees the evolution gets the class of the evolved player, not the own one.
    /// </summary>
    /// <param name="rewardType">The type of the evolution.</param>
    [TestCase(QuestRewardType.CharacterEvolutionFirstToSecond)]
    [TestCase(QuestRewardType.CharacterEvolutionSecondToThird)]
    public async ValueTask ObserverGetsClassOfEvolvedPlayerAsync(QuestRewardType rewardType)
    {
        var evolved = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        evolved.Id = 0x1234;
        evolved.SelectedCharacter!.CharacterClass = new BasicModel.CharacterClass { Number = SoulMaster };
        var (observer, output) = await CreateObserverAsync().ConfigureAwait(false);
        observer.SelectedCharacter!.CharacterClass = new BasicModel.CharacterClass { Number = BladeKnight };
        output.SetLength(0);

        await new LegacyQuestRewardPlugIn(observer).ShowAsync(evolved, rewardType, 0, null).ConfigureAwait(false);

        LegacyQuestReward packet = output.ToArray().AsMemory();
        Assert.Multiple(() =>
        {
            Assert.That(packet.Header.Code, Is.EqualTo(LegacyQuestReward.Code));
            Assert.That(packet.PlayerId, Is.EqualTo(evolved.GetId(observer)));
            Assert.That(packet.Count >> 3, Is.EqualTo(SoulMaster));
        });
    }

    /// <summary>
    /// Players who meet the evolved player later get the new class, although the appearance with the
    /// previous class was already cached.
    /// </summary>
    [Test]
    public async ValueTask CachedAppearanceGetsNewClassAsync()
    {
        var player = await PlayerTestHelper.CreatePlayerAsync().ConfigureAwait(false);
        var serializer = new AppearanceSerializerExtended();
        var appearance = new byte[serializer.NeededSpace];
        var previousClass = player.SelectedCharacter!.CharacterClass!;
        serializer.WriteAppearanceData(appearance, player.AppearanceData, true);
        Assert.That(appearance[0], Is.EqualTo(previousClass.Number), "class before the quest");

        player.SelectedCharacter.CharacterClass = new BasicModel.CharacterClass { Number = SoulMaster };
        player.ApplyCharacterClassChange(previousClass);

        serializer.WriteAppearanceData(appearance, player.AppearanceData, true);
        Assert.That(appearance[0], Is.EqualTo(SoulMaster), "class after the quest");
    }
    private static async ValueTask<(RemotePlayer Player, MemoryStream Output)> CreateObserverAsync()
    {
        var configuration = PlayerTestHelper.CreateGameConfiguration();
        var manager = new PlugInManager(null, NullLoggerFactory.Instance, null, null);
        var maps = new MapInitializer(configuration, new NullLogger<MapInitializer>(), NullDropGenerator.Instance, null);
        var context = new GameServerContext(
            new BasicModel.GameServerDefinition { GameConfiguration = configuration, ServerConfiguration = new BasicModel.GameServerConfiguration() },
            new Mock<IGuildServer>().Object,
            new Mock<IEventPublisher>().Object,
            new Mock<ILoginServer>().Object,
            new Mock<IFriendServer>().Object,
            new InMemoryPersistenceContextProvider(),
            maps,
            NullLoggerFactory.Instance,
            manager,
            NullDropGenerator.Instance,
            new ConfigurationChangeMediator());
        maps.PlugInManager = context.PlugInManager;
        maps.PathFinderPool = context.PathFinderPool;
        var (player, output) = CastleSiegeRemoteViewTestHelper.CreatePlayer(context);
        await PlayerTestHelper.EnterWorldAsync(player, PlayerTestHelper.CreateCharacter(context)).ConfigureAwait(false);
        return (player, output);
    }
}
